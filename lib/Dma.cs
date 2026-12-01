// The RP2350's DMA: 16 channels that move data between memory and
// peripherals while the processor does something else: a buffer to a PIO
// state machine or the SPI's FIFO, a peripheral's FIFO into a buffer,
// memory to memory. Only for programs built with ./build.sh --pico2.
//
//   DmaChannel dma = DmaChannel.Claim();
//   dma.Write<uint>(pixels, leds.TxFifoAddress, leds.TxRequest);   // waits
//   dma.Copy<byte>(from, to);                                        // memory to memory
//
// Write, Read and Copy wait until the transfer is done, so the spans they
// take stay alive for it: safe. Start doesn't wait: it takes addresses,
// and the memory must stay put and alive until IsBusy is false (unsafe,
// with a SAFETY comment saying why it does).
//
// Before a transfer starts, Interlocked.MemoryBarrier: the processor's
// writes to the buffer reach memory before the DMA reads it (step 0's
// rule: a register write orders nothing else). After it, another, so reads
// of what DMA wrote aren't moved before the wait.

using System;
using System.Runtime.CompilerServices;
using System.Threading;
using Hardware;
using Request = Rp2350.DmaBlock.ChCtrlTrigValue.TreqSelValues;

namespace Rp2350
{
    /// <summary>A DMA channel. Its number: copying one is free.</summary>
    public readonly struct DmaChannel
    {
        static int s_claimed;

        /// <summary>The channel, 0 to 15.</summary>
        public int Number { get; }

        DmaChannel(int number) => Number = number;

        /// <summary>Takes a channel no one else has.</summary>
        public static DmaChannel Claim()
        {
            if ((Chip.Resets.Reset.Read().Raw & ResetsBlock.ResetValue.DmaBit.Raw) != 0)
                Peripherals.Restart(ResetsBlock.ResetValue.DmaBit);
            for (int n = 0; n < 16; n++)
            {
                int bit = 1 << n;
                int claimed = Volatile.Read(ref s_claimed);
                if ((claimed & bit) == 0 && Interlocked.CompareExchange(ref s_claimed, claimed | bit, claimed) == claimed)
                    return new DmaChannel(n);
            }
            throw new InvalidOperationException("All 16 DMA channels are taken.");
        }

        /// <summary>Gives the channel back, once it is idle.</summary>
        public void Release()
        {
            Wait();
            int bit = 1 << Number;
            int claimed;
            do
                claimed = Volatile.Read(ref s_claimed);
            while (Interlocked.CompareExchange(ref s_claimed, claimed & ~bit, claimed) != claimed);
        }

        /// <summary>Whether a transfer is still going.</summary>
        public bool IsBusy => Chip.Dma.ChCtrlTrig(Number).Read().Busy;

        /// <summary>Waits until the transfer is done.</summary>
        public void Wait()
        {
            while (IsBusy) { }
            Interlocked.MemoryBarrier();
        }

        /// <summary>Copies <paramref name="source"/> into <paramref name="destination"/> (as long), memory to memory, and waits.</summary>
        public void Copy<T>(ReadOnlySpan<T> source, Span<T> destination) where T : unmanaged
        {
            if (destination.Length < source.Length)
                throw new ArgumentException("The destination is shorter than the source.", nameof(destination));
            if (source.IsEmpty)
                return;
            unsafe
            {
                // SAFETY: the spans are alive and fixed until Wait returns.
                fixed (T* from = source)
                fixed (T* to = destination)
                {
                    Start(from, to, source.Length, Size<T>(), incrementRead: true, incrementWrite: true, Request.Permanent);
                    Wait();
                }
            }
        }

        /// <summary>Writes <paramref name="source"/> to the peripheral register at <paramref name="register"/>, paced by <paramref name="request"/>, and waits.</summary>
        public void Write<T>(ReadOnlySpan<T> source, nuint register, Request request) where T : unmanaged
        {
            if (source.IsEmpty)
                return;
            unsafe
            {
                // SAFETY: the span is alive and fixed until Wait returns.
                fixed (T* from = source)
                {
                    Start(from, (void*)register, source.Length, Size<T>(), incrementRead: true, incrementWrite: false, request);
                    Wait();
                }
            }
        }

        /// <summary>Fills <paramref name="destination"/> from the peripheral register at <paramref name="register"/>, paced by <paramref name="request"/>, and waits.</summary>
        public void Read<T>(nuint register, Span<T> destination, Request request) where T : unmanaged
        {
            if (destination.IsEmpty)
                return;
            unsafe
            {
                // SAFETY: the span is alive and fixed until Wait returns.
                fixed (T* to = destination)
                {
                    Start((void*)register, to, destination.Length, Size<T>(), incrementRead: false, incrementWrite: true, request);
                    Wait();
                }
            }
        }

        static DmaBlock.ChCtrlTrigValue.DataSizeValues Size<T>() where T : unmanaged
        {
            int size = Unsafe.SizeOf<T>();
            return size switch
            {
                1 => DmaBlock.ChCtrlTrigValue.DataSizeValues.SizeByte,
                2 => DmaBlock.ChCtrlTrigValue.DataSizeValues.SizeHalfword,
                4 => DmaBlock.ChCtrlTrigValue.DataSizeValues.SizeWord,
                _ => throw new ArgumentException("DMA moves items of 1, 2 or 4 bytes."),
            };
        }

        /// <summary>
        /// Starts moving <paramref name="count"/> items from <paramref name="read"/>
        /// to <paramref name="write"/> and returns at once. Unsafe: both must
        /// stay where they are, and alive, until IsBusy is false.
        /// </summary>
        public unsafe void Start(void* read, void* write, int count, DmaBlock.ChCtrlTrigValue.DataSizeValues size,
            bool incrementRead, bool incrementWrite, Request request)
        {
            if (count <= 0 || count > 0x0fffffff)
                throw new ArgumentOutOfRangeException(nameof(count));
            if (IsBusy)
                throw new InvalidOperationException("The DMA channel is still busy.");
            DmaBlock r = Chip.Dma;
            int n = Number;
            r.ChReadAddr(n).Write((uint)read);
            r.ChWriteAddr(n).Write((uint)write);
            r.ChTransCount(n).Write(new DmaBlock.ChTransCountValue(0).WithCount((uint)count));
            // The buffer's bytes in memory before the channel goes.
            Interlocked.MemoryBarrier();
            r.ChCtrlTrig(n).Write(new DmaBlock.ChCtrlTrigValue(0)
                .WithEn(true).WithDataSize(size)
                .WithIncrRead(incrementRead).WithIncrWrite(incrementWrite)
                .WithTreqSel(request)
                .WithChainTo((uint)n)      // to itself: no chaining
                .WithIrqQuiet(true));
        }
    }
}
