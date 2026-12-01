# Models

`stories260K.bin` and `tok512.bin` are Andrej Karpathy's smallest TinyStories
model (about 260,000 parameters) and its 512-token tokenizer, in llama2.c's
formats, from https://huggingface.co/karpathy/tinyllamas (`stories260K/`),
under the MIT license.

`answers290K.bin` and `tok1024answers.bin` are a model of the same shape
with a 1,024-token tokenizer, trained in this repository to answer questions
(`samples/C64Llm/answers/`, which says how to train it again).

`samples/Llama.cs` compiles stories260K and its tokenizer into the program: `build.sh` turns them
into byte literals (`bin/gen/Stories260K.cs`, by `scripts/llama-model-cs.sh`), so the program needs no files
when it runs, on any target.
