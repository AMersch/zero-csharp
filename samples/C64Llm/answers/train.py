"""Trains the C64's question-answering model: stories260K's shape (5 layers,
64 channels, 8 heads sharing 4 key/value heads, 512 tokens), on data.py's
questions, with a tokenizer of its own.

    python train.py [--steps N] [--vocab N] [--out DIR]

writes DIR/answers.bin (llama2.c's model file, which tool/'s pack reads),
DIR/tok<vocab>answers.bin (llama2.c's tokenizer file) and .model
(SentencePiece's), and prints what the model gets right on the test sets.

The vocabulary is 1,024 tokens by default, twice stories260K's: of 512, the
256 bytes and the single characters leave fewer than 200 for words, and a
question took a dozen tokens, each a pass through the whole model.

The model is llama2.c's, in PyTorch: RMS norm, rotary positions on adjacent
pairs of channels, grouped-query attention, a SwiGLU block, the embeddings as
the classifier. The arithmetic must be the same as tool/Float.fs's, which the
integer model on the C64 is measured against.
"""

import argparse
import math
import os
import random
import struct
import time

import sentencepiece as spm
import torch
import torch.nn as nn
import torch.nn.functional as F

import data

DIM, HIDDEN, LAYERS, HEADS, KV_HEADS, SEQ_LEN = 64, 172, 5, 8, 4, 128
VOCAB = 1024  # --vocab
BOS, NEWLINE = 1, 10 + 3  # "\n" is its byte's token, the byte plus 3

# ---- the tokenizer ------------------------------------------------------------


def train_tokenizer(d, prefix):
    rng = random.Random(7)
    lines = []
    for _ in range(200_000):
        q, a = d.sample(rng)
        lines += [q, a]
    with open(prefix + ".txt", "w") as f:
        f.write("\n".join(lines))
    spm.SentencePieceTrainer.train(
        input=prefix + ".txt", model_prefix=prefix, model_type="bpe", vocab_size=VOCAB,
        self_test_sample_size=0, input_format="text", character_coverage=1.0, num_threads=8,
        split_digits=True, allow_whitespace_only_pieces=True, byte_fallback=True,
        unk_surface=r" \342\201\207 ", normalization_rule_name="identity")
    os.remove(prefix + ".txt")


class Tokenizer:
    """llama2.c's tokenizer, as Machine.fs's encode runs it on the C64: a
    space first, a piece per character (or its byte + 3), then the adjacent
    pair whose joined piece scores highest is merged, again and again."""

    def __init__(self, model):
        self.sp = spm.SentencePieceProcessor(model_file=model)
        self.pieces, self.scores = [], []
        for i in range(self.sp.vocab_size()):
            t = self.sp.id_to_piece(i)
            if i == self.sp.bos_id():
                t = "\n<s>\n"
            elif i == self.sp.eos_id():
                t = "\n</s>\n"
            self.pieces.append(t.replace("▁", " ").encode())
            self.scores.append(self.sp.get_score(i))
        self.ids = {}
        for i, p in enumerate(self.pieces):
            self.ids.setdefault(p, i)  # the first id keeps a duplicated piece

    def encode(self, text, bos=True):
        """text's ids, as the C64 makes them (with BOS first)."""
        ids = [BOS] if bos else []
        raw = text.encode()
        if raw and b" " in self.ids:
            ids.append(self.ids[b" "])
        for b in raw:
            ids.append(self.ids.get(bytes([b]), b + 3))
        while True:
            best, best_score, best_id = -1, None, -1
            for p in range(1 if bos else 0, len(ids) - 1):
                joined = self.pieces[ids[p]] + self.pieces[ids[p + 1]]
                i = self.ids.get(joined)
                if i is not None and (best_score is None or self.scores[i] > best_score):
                    best, best_score, best_id = p, self.scores[i], i
            if best < 0:
                return ids
            ids[best:best + 2] = [best_id]

    def decode(self, ids):
        out = b""
        for i in ids:
            p = self.pieces[i]
            if p.startswith(b"<0x") and len(p) == 6:
                p = bytes([int(p[3:5], 16)])
            out += p
        return out.decode(errors="replace")

    def write(self, path):
        """llama2.c's tokenizer file: the longest piece's length, then a score
        (float) and a length-prefixed piece for each token."""
        with open(path, "wb") as f:
            f.write(struct.pack("I", max(len(p) for p in self.pieces)))
            for p, s in zip(self.pieces, self.scores):
                f.write(struct.pack("fI", s, len(p)))
                f.write(p)


def example(tok, question, answer):
    """The ids of a question and its answer, and from where the loss counts:
    BOS question "\\n" answer BOS. The model learns only the answer and the
    BOS that ends it; the question is the user's."""
    q = tok.encode(question + "\n")
    a = tok.encode(answer, bos=False)
    return q + a + [BOS], len(q) - 1


# ---- the model ----------------------------------------------------------------


class RMSNorm(nn.Module):
    def __init__(self, dim):
        super().__init__()
        self.weight = nn.Parameter(torch.ones(dim))

    def forward(self, x):
        return x * torch.rsqrt(x.pow(2).mean(-1, keepdim=True) + 1e-5) * self.weight


def rope(x, cos, sin):
    # Pairs of adjacent channels (0, 1), (2, 3), ... turned by each position's
    # angles, as llama2.c's run.c does.
    x0, x1 = x[..., 0::2], x[..., 1::2]
    return torch.stack((x0 * cos - x1 * sin, x0 * sin + x1 * cos), -1).flatten(-2)


class Block(nn.Module):
    def __init__(self):
        super().__init__()
        hs = DIM // HEADS
        self.attention_norm, self.ffn_norm = RMSNorm(DIM), RMSNorm(DIM)
        self.wq = nn.Linear(DIM, DIM, bias=False)
        self.wk = nn.Linear(DIM, KV_HEADS * hs, bias=False)
        self.wv = nn.Linear(DIM, KV_HEADS * hs, bias=False)
        self.wo = nn.Linear(DIM, DIM, bias=False)
        self.w1 = nn.Linear(DIM, HIDDEN, bias=False)
        self.w2 = nn.Linear(HIDDEN, DIM, bias=False)
        self.w3 = nn.Linear(DIM, HIDDEN, bias=False)

    def forward(self, x, cos, sin):
        b, t, _ = x.shape
        hs = DIM // HEADS
        h = self.attention_norm(x)
        q = rope(self.wq(h).view(b, t, HEADS, hs), cos, sin).transpose(1, 2)
        k = rope(self.wk(h).view(b, t, KV_HEADS, hs), cos, sin).transpose(1, 2)
        v = self.wv(h).view(b, t, KV_HEADS, hs).transpose(1, 2)
        # Head i reads key/value head i / (HEADS / KV_HEADS).
        k = k.repeat_interleave(HEADS // KV_HEADS, dim=1)
        v = v.repeat_interleave(HEADS // KV_HEADS, dim=1)
        y = F.scaled_dot_product_attention(q, k, v, is_causal=True)
        x = x + self.wo(y.transpose(1, 2).reshape(b, t, DIM))
        h = self.ffn_norm(x)
        return x + self.w2(F.silu(self.w1(h)) * self.w3(h))


class Model(nn.Module):
    def __init__(self):
        super().__init__()
        self.embedding = nn.Embedding(VOCAB, DIM)
        self.layers = nn.ModuleList(Block() for _ in range(LAYERS))
        self.norm = RMSNorm(DIM)
        hs = DIM // HEADS
        freqs = 1.0 / (10000.0 ** (torch.arange(0, hs, 2).float() / hs))
        angles = torch.outer(torch.arange(SEQ_LEN).float(), freqs)
        self.register_buffer("cos", angles.cos()[None, :, None, :], persistent=False)
        self.register_buffer("sin", angles.sin()[None, :, None, :], persistent=False)
        for name, p in self.named_parameters():
            if p.dim() == 2:
                nn.init.normal_(p, std=0.02)
            if name.endswith(("wo.weight", "w2.weight")):
                nn.init.normal_(p, std=0.02 / math.sqrt(2 * LAYERS))

    def forward(self, ids):
        t = ids.shape[1]
        x = self.embedding(ids)
        for layer in self.layers:
            x = layer(x, self.cos[:, :t], self.sin[:, :t])
        return self.norm(x) @ self.embedding.weight.T

    def write(self, path):
        """llama2.c's model file (version 0): seven int32 of shape, the vocab
        positive as the classifier is the embedding table, then the weights
        in float32, each kind for all layers together."""
        with open(path, "wb") as f:
            f.write(struct.pack("7i", DIM, HIDDEN, LAYERS, HEADS, KV_HEADS, VOCAB, SEQ_LEN))

            def put(t):
                f.write(t.detach().cpu().float().contiguous().numpy().tobytes())

            put(self.embedding.weight)
            for name in ["attention_norm.weight", "wq.weight", "wk.weight", "wv.weight", "wo.weight",
                         "ffn_norm.weight", "w1.weight", "w2.weight", "w3.weight"]:
                for layer in self.layers:
                    put(layer.get_parameter(name))
            put(self.norm.weight)


# ---- training and testing ---------------------------------------------------------


def batch(tok, d, rng, n, device):
    seqs, starts = zip(*(example(tok, *d.sample(rng)) for _ in range(n)))
    t = max(len(s) for s in seqs)
    x = torch.zeros(n, t - 1, dtype=torch.long)
    y = torch.full((n, t - 1), -1, dtype=torch.long)
    for i, (s, start) in enumerate(zip(seqs, starts)):
        x[i, :len(s) - 1] = torch.tensor(s[:-1])
        y[i, start:len(s) - 1] = torch.tensor(s[start + 1:])
    return x.to(device), y.to(device)


@torch.no_grad()
def answer(model, tok, question, device, limit=24):
    ids = tok.encode(question + "\n")
    out = []
    for _ in range(limit):
        logits = model(torch.tensor([ids], device=device))[0, -1]
        token = int(logits.argmax())
        if token == BOS:
            break
        ids.append(token)
        out.append(token)
    return tok.decode(out).strip()


def test(model, tok, sets, device, n=None):
    model.eval()
    scores = {}
    for name, items in sets.items():
        items = items if n is None else items[:: max(1, len(items) // n)]
        right = sum(answer(model, tok, q, device) == a for q, a in items)
        scores[name] = (right, len(items))
    model.train()
    return scores


def report(scores):
    return "  ".join(f"{k} {r}/{n} ({100 * r / n:.1f}%)" for k, (r, n) in scores.items())


def main():
    global VOCAB
    ap = argparse.ArgumentParser()
    ap.add_argument("--steps", type=int, default=30_000)
    ap.add_argument("--batch", type=int, default=256)
    ap.add_argument("--lr", type=float, default=3e-3)
    ap.add_argument("--vocab", type=int, default=VOCAB)
    ap.add_argument("--out", default="out")
    args = ap.parse_args()
    VOCAB = args.vocab
    os.makedirs(args.out, exist_ok=True)
    device = "mps" if torch.backends.mps.is_available() else "cpu"
    torch.manual_seed(0)

    d = data.Data()
    prefix = os.path.join(args.out, f"tok{VOCAB}answers")
    if not os.path.exists(prefix + ".model"):
        train_tokenizer(d, prefix)
    tok = Tokenizer(prefix + ".model")
    tok.write(prefix + ".bin")
    sets = d.test_sets()
    lengths = [len(example(tok, q, a)[0]) for q, a in sets["seen"] + sets["unknown"]]
    print(f"{len(d.facts)} facts; tokens per example: mean {sum(lengths) / len(lengths):.1f}, most {max(lengths)}")

    model = Model().to(device)
    print(f"{sum(p.numel() for p in model.parameters()):,} parameters on {device}")
    decay = [p for p in model.parameters() if p.dim() == 2]
    other = [p for p in model.parameters() if p.dim() < 2]
    opt = torch.optim.AdamW([{"params": decay, "weight_decay": 0.01}, {"params": other, "weight_decay": 0.0}],
                            lr=args.lr, betas=(0.9, 0.95))
    rng = random.Random(0)
    started = time.time()
    for step in range(1, args.steps + 1):
        warm = min(1.0, step / 500)
        lr = args.lr * warm * (0.05 + 0.95 * 0.5 * (1 + math.cos(math.pi * step / args.steps)))
        for g in opt.param_groups:
            g["lr"] = lr
        x, y = batch(tok, d, rng, args.batch, device)
        loss = F.cross_entropy(model(x).view(-1, VOCAB), y.view(-1), ignore_index=-1)
        opt.zero_grad(set_to_none=True)
        loss.backward()
        torch.nn.utils.clip_grad_norm_(model.parameters(), 1.0)
        opt.step()
        if step % 1000 == 0 or step == args.steps:
            line = f"step {step} loss {loss.item():.3f} lr {lr:.5f} {time.time() - started:.0f} s"
            if step % 5000 == 0 or step == args.steps:
                line += "  " + report(test(model, tok, sets, device, n=200))
            print(line, flush=True)
            model.write(os.path.join(args.out, "answers.bin"))
    print("final:", report(test(model, tok, sets, device)))


if __name__ == "__main__":
    main()
