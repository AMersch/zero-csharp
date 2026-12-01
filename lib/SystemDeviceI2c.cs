// .NET IoT's I2C types (System.Device.I2c in dotnet/iot), over the RP2350's
// I2C driver (lib/I2c.cs), so that a dotnet/iot device binding's code
// builds as it is: it takes an I2cDevice, made with I2cDevice.Create.
//
//   I2cDevice device = I2cDevice.Create(new I2cConnectionSettings(1, 0x76));
//   var sensor = new SomeBinding(device);       // a binding's own constructor
//
// The bus opens on the Pico 2's default pins, as the pico-sdk's: I2C0 on
// GP4 (SDA) and GP5 (SCL), I2C1 on GP6 and GP7, at 100 kHz. For other pins
// or speeds, open the bus with Rp2350.I2cController.Open and wrap a device of it:
// controller.Target(0x76).AsSystemDevice().
//
// A failed transfer throws IOException, as dotnet/iot's Linux driver does.
// Not here: QueryComponentInformation. Only for programs built with
// ./build.sh --pico2. A file using both these and Rp2350's I2cDevice must
// say which it means (an alias, or the full name).

using System;
using System.IO;

namespace System.Device.I2c
{
    /// <summary>Which bus and address a device is at, as dotnet/iot has it.</summary>
    public sealed class I2cConnectionSettings : IEquatable<I2cConnectionSettings>
    {
        /// <summary>A device at <paramref name="deviceAddress"/> (7 bits) on bus <paramref name="busId"/> (0 or 1).</summary>
        public I2cConnectionSettings(int busId, int deviceAddress)
        {
            BusId = busId;
            DeviceAddress = deviceAddress;
        }

        /// <summary>The bus: 0 or 1.</summary>
        public int BusId { get; }

        /// <summary>The device's 7-bit address.</summary>
        public int DeviceAddress { get; }

        public bool Equals(I2cConnectionSettings? other) =>
            other is not null && BusId == other.BusId && DeviceAddress == other.DeviceAddress;

        public override bool Equals(object? obj) => obj is I2cConnectionSettings other && Equals(other);

        public override int GetHashCode() => BusId * 128 + DeviceAddress;
    }

    /// <summary>A device on an I2C bus, as dotnet/iot has it.</summary>
    public abstract class I2cDevice : IDisposable
    {
        /// <summary>Its bus and address.</summary>
        public abstract I2cConnectionSettings ConnectionSettings { get; }

        /// <summary>The device the settings name, its bus opened on the Pico 2's default pins.</summary>
        public static I2cDevice Create(I2cConnectionSettings settings)
        {
            ArgumentNullException.ThrowIfNull(settings);
            return I2cBus.Create(settings.BusId).CreateDevice(settings.DeviceAddress);
        }

        /// <summary>Reads one byte.</summary>
        public virtual byte ReadByte()
        {
            Span<byte> one = stackalloc byte[1];
            Read(one);
            return one[0];
        }

        /// <summary>Fills <paramref name="buffer"/> from the device. IOException if it fails.</summary>
        public abstract void Read(Span<byte> buffer);

        /// <summary>Writes one byte.</summary>
        public virtual void WriteByte(byte value) => Write([value]);

        /// <summary>Writes <paramref name="buffer"/> to the device. IOException if it fails.</summary>
        public abstract void Write(ReadOnlySpan<byte> buffer);

        /// <summary>Writes, then reads without letting go of the bus (a repeated start).</summary>
        public abstract void WriteRead(ReadOnlySpan<byte> writeBuffer, Span<byte> readBuffer);

        /// <summary>Nothing to let go of here; there for code that disposes devices.</summary>
        public void Dispose()
        {
            Dispose(true);
        }

        protected virtual void Dispose(bool disposing) { }
    }

    /// <summary>An I2C bus, as dotnet/iot has it.</summary>
    public abstract class I2cBus : IDisposable
    {
        /// <summary>Bus <paramref name="busId"/> (0 or 1), opened on the Pico 2's default pins at 100 kHz.</summary>
        public static I2cBus Create(int busId)
        {
            if ((uint)busId > 1)
                throw new ArgumentOutOfRangeException(nameof(busId), "The RP2350 has I2C0 and I2C1.");
            // I2C0 on GP4/GP5 (the pico-sdk's default), I2C1 on GP6/GP7.
            return new Rp2350I2cBus(Rp2350.I2cController.Open(busId, busId == 0 ? 4 : 6, busId == 0 ? 5 : 7));
        }

        /// <summary>The device at <paramref name="deviceAddress"/> on this bus.</summary>
        public abstract I2cDevice CreateDevice(int deviceAddress);

        /// <summary>Forgets a device; nothing to let go of here.</summary>
        public abstract void RemoveDevice(int deviceAddress);

        public void Dispose()
        {
            Dispose(true);
        }

        protected virtual void Dispose(bool disposing) { }
    }

    sealed class Rp2350I2cBus(Rp2350.I2cController bus) : I2cBus
    {
        public override I2cDevice CreateDevice(int deviceAddress) => new Rp2350I2cDevice(bus.Target(deviceAddress));

        public override void RemoveDevice(int deviceAddress) { }
    }

    sealed class Rp2350I2cDevice(Rp2350.I2cTarget device) : I2cDevice
    {
        readonly I2cConnectionSettings _settings = new(device.Controller.BusId, device.DeviceAddress);

        public override I2cConnectionSettings ConnectionSettings => _settings;

        public override void Read(Span<byte> buffer) => device.Read(buffer);

        public override void Write(ReadOnlySpan<byte> buffer) => device.Write(buffer);

        public override void WriteRead(ReadOnlySpan<byte> writeBuffer, Span<byte> readBuffer) => device.WriteRead(writeBuffer, readBuffer);
    }
}

namespace Rp2350
{
    /// <summary>The RP2350's I2C targets as dotnet/iot's devices.</summary>
    public static class I2cTargetExtensions
    {
        /// <summary>The device as a System.Device.I2c.I2cDevice, for a dotnet/iot binding: its bus keeps its pins and speed.</summary>
        public static System.Device.I2c.I2cDevice AsSystemDevice(this I2cTarget target) => new System.Device.I2c.Rp2350I2cDevice(target);
    }
}
