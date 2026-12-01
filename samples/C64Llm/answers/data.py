"""Questions and answers for the C64's question-answering model.

Every fact is asked in several ways ("templates"). Some templates, and some of
the names and items that fill them, are kept out of training: the test sets
ask with those, to measure what the model does with a question it has never
seen, not only with the ones it learned.

Questions the model can't answer get "I don't know.": questions about the
person asking (their kitchen, their keys), about made-up countries, elements
and books, and about real things this model was never taught (a country's
population). The model can't look up what it knows; it only learns which
questions look like the ones answered "I don't know." The test sets measure
how far that carries.
"""

import random

import facts

IDK = "I don't know."

# ---- known facts --------------------------------------------------------------


class Fact:
    """One fact: questions to train with, questions to test with, the answer."""

    def __init__(self, train, test, answer):
        self.train, self.test, self.answer = train, test, answer


def _answer(text):
    text = text[0].upper() + text[1:]
    return text if text[-1] in ".!?" else text + "."


def _fill(templates, **slots):
    return [t.format(**slots) for t in templates]


CAPITAL = (["what is the capital of {x}", "what's the capital of {x}", "capital of {x}",
            "the capital of {x}", "what is {x}'s capital", "which city is the capital of {x}",
            "name the capital of {x}", "tell me the capital of {x}", "{x} capital",
            "what is the capital city of {x}"],
           ["what city is the capital of {x}", "do you know the capital of {x}",
            "{x}'s capital city", "whats the capital of {x}"])
CAPITAL_OF = (["{x} is the capital of which country", "which country has the capital {x}",
               "where is {x}", "{x} is in which country", "what country is {x} in",
               "which country is {x} in"],
              ["which country is {x} the capital of", "in which country is {x}"])
CONTINENT = (["which continent is {x} in", "what continent is {x} on", "where is {x}",
              "{x} is on which continent", "on which continent is {x}", "what continent is {x} in"],
             ["in which continent is {x}", "{x} is in which continent"])
CURRENCY = (["what is the currency of {x}", "what currency does {x} use", "what money is used in {x}",
             "{x} currency", "what is the money of {x} called", "what is the currency in {x}"],
            ["which currency is used in {x}", "what do people pay with in {x}"])
STATE = (["what is the capital of {x}", "capital of {x}", "what is the capital of the state of {x}",
          "{x} capital", "which city is the capital of {x}", "what's the capital of {x}"],
         ["what city is the capital of {x}", "{x}'s capital city"])
SYMBOL = (["what is the symbol for {x}", "what is the chemical symbol of {x}", "{x} symbol",
           "what is {x}'s symbol", "what is the symbol of {x}"],
          ["which symbol does {x} have", "chemical symbol for {x}"])
ELEMENT_OF = (["which element has the symbol {x}", "what element is {x}", "{x} is the symbol for which element",
               "what is the element {x}"],
              ["what element has the symbol {x}", "the symbol {x} stands for which element"])
NUMBER_OF = (["what is the atomic number of {x}", "{x} atomic number", "what is {x}'s atomic number"],
             ["which atomic number does {x} have"])
ELEMENT_NUMBER = (["which element has atomic number {x}", "what element is number {x}"],
                  ["element number {x} is which element"])
YOUNG = (["what is a baby {x} called", "what do you call a baby {x}", "a baby {x} is called",
          "what is the name for a baby {x}"],
         ["what is a young {x} called", "what is the word for a baby {x}"])
SOUND = (["what sound does a {x} make", "what does a {x} say", "what noise does a {x} make"],
         ["how does a {x} sound", "what sound do {x}s make"])
LEGS = (["how many legs does a {x} have", "how many legs has a {x}", "a {x} has how many legs"],
        ["how many legs do {x}s have"])
PLUS = (["what is {a} plus {b}", "what is {a} + {b}", "{a} plus {b}", "{a}+{b}", "add {a} and {b}",
         "what is {a} and {b}"],
        ["how much is {a} plus {b}", "what do you get if you add {a} and {b}"])
TIMES = (["what is {a} times {b}", "what is {a} x {b}", "{a} times {b}", "{a}*{b}", "multiply {a} by {b}",
          "what is {a} multiplied by {b}"],
         ["how much is {a} times {b}", "what do you get if you multiply {a} by {b}"])

# Wrappers around any question: the test ones are never trained with.
WRAP = (["{q}", "{q}", "{q}", "{q}", "tell me {q}", "please tell me {q}", "do you know {q}"],
        ["can you tell me {q}", "i want to know {q}", "{q} please"])

# Cities whose name is also a country's, or that are better known elsewhere:
# "where is victoria" shouldn't answer Seychelles.
_NO_REVERSE = {"Djibouti", "Luxembourg", "Monaco", "San Marino", "Singapore", "Vatican City",
               "Victoria", "Georgetown", "San Jose", "Kingston", "Saint John's", "Saint George's"}


def _country_names(country):
    return [country] + facts.ALIASES.get(country, [])


def known_facts():
    out = []

    def add(templates, names, answer):
        train = [q for n in names for q in _fill(templates[0], x=n)]
        test = [q for n in names for q in _fill(templates[1], x=n)]
        out.append(Fact(train, test, _answer(answer)))

    for country, capital, continent in facts.COUNTRIES:
        names = _country_names(country)
        if capital:
            add(CAPITAL, names, capital)
            if capital not in _NO_REVERSE and "," not in capital:
                add(CAPITAL_OF, [capital], country)
        if continent:
            add(CONTINENT, names, continent)
        if country in facts.CURRENCIES:
            add(CURRENCY, names, facts.CURRENCIES[country])
    for state, capital in facts.US_STATES:
        # "capital of georgia" is the country's (its answer names both).
        add(STATE, ["the state of " + state] if state == "Georgia" else [state], capital)
    for element, symbol, number in facts.ELEMENTS:
        names = [element] + facts.ELEMENT_ALIASES.get(element, [])
        add(SYMBOL, names, symbol)
        add(ELEMENT_OF, [symbol], element)
        add(NUMBER_OF, names, str(number))
        add(ELEMENT_NUMBER, [str(number)], element)
    for forms, answer in facts.GENERAL:
        out.append(Fact(forms, forms, _answer(answer)))
    for animal, young in facts.YOUNG:
        add(YOUNG, [animal], young)
    for animal, sound in facts.SOUNDS:
        add(SOUND, [animal], sound)
    for animal, legs in facts.LEGS:
        add(LEGS, [animal], legs)
    words = facts.NUMBER_WORDS
    for a in range(11):
        for b in range(11):
            pairs = [(str(a), str(b)), (words[a], words[b])]
            out.append(Fact([q for x, y in pairs for q in _fill(PLUS[0], a=x, b=y)],
                            [q for x, y in pairs for q in _fill(PLUS[1], a=x, b=y)], _answer(str(a + b))))
    for a in range(1, 11):
        for b in range(1, 11):
            pairs = [(str(a), str(b)), (words[a], words[b])]
            out.append(Fact([q for x, y in pairs for q in _fill(TIMES[0], a=x, b=y)],
                            [q for x, y in pairs for q in _fill(TIMES[1], a=x, b=y)], _answer(str(a * b))))
    return out


# ---- questions it can't answer -------------------------------------------------

PERSONAL = (["how many {item} do i have in the {place}", "how much {item} do i have in the {place}",
             "how many {item} are in my {place}", "where did i put my {thing}", "where is my {thing}",
             "what is my {relation}'s name", "what is my name", "how old am i", "how old is my {relation}",
             "what did i eat for {meal}", "what will i eat for {meal}", "what am i thinking",
             "what number am i thinking of", "what is in my {place}", "is my {thing} in the {place}",
             "what color is my {thing}", "when is my {relation}'s birthday", "where do i live",
             "what is my phone number", "what time is it", "what day is it today",
             "what is the weather today", "will it rain tomorrow", "who will win the next {event}",
             "what will happen tomorrow", "what is my password", "how much money do i have",
             "what did my {relation} say", "how many {item} did i buy", "who is at the door",
             "do i have {item} in my {place}", "are there {item} in the {place}",
             "is there any {item} in my {place}", "how many {item} are there in my {place}",
             "did i leave my {thing} in the {place}", "what is my {relation} doing",
             "what does my {relation} like", "where is my {relation}", "how much do i weigh",
             "what did i do yesterday", "what will i do tomorrow", "where was i born",
             "what is my job", "what car do i drive", "who is my best friend",
             "how many {item} does my {relation} have", "is my {relation} at home",
             "did my {relation} call", "do i need to buy {item}", "have i got {item} at home",
             "what is my favourite {category}", "can you see my {thing}", "is it cold outside",
             "what is the score of the {event}", "how many {item} should i buy"],
            ["how many {item} are left in my {place}", "do i have any {item} in the {place}",
             "what is my {relation} doing right now", "where is my {thing} now",
             "what is my favorite {category}", "what score did i get", "how tall am i",
             "what is in my pocket", "how much {item} is in my {place}"])
ITEMS = (["potatoes", "apples", "eggs", "onions", "cookies", "carrots", "bananas", "tomatoes", "milk",
          "bread", "cheese", "rice", "sugar", "socks", "shoes", "books", "pencils", "cups", "plates",
          "toys", "coins", "candles", "oranges", "flour"],
         ["lemons", "biscuits", "jam", "pasta", "butter", "spoons", "batteries", "towels"])
PLACES = (["kitchen", "fridge", "garage", "basement", "bag", "car", "cupboard", "pantry", "room",
           "house", "drawer", "garden", "box", "office"],
          ["attic", "shed", "freezer", "suitcase"])
THINGS = (["keys", "glasses", "phone", "wallet", "umbrella", "hat", "car", "remote", "bike", "coat",
           "book", "ring", "watch", "bag"],
          ["headphones", "passport", "scarf", "charger"])
RELATIONS = (["mother", "father", "sister", "brother", "friend", "dog", "cat", "teacher",
              "neighbour", "boss", "grandmother", "wife", "husband", "son", "daughter"],
             ["uncle", "cousin", "aunt", "grandfather"])
MEALS = ["breakfast", "lunch", "dinner"]
EVENTS = ["election", "world cup", "match", "race", "lottery", "game"]
CATEGORIES = ["color", "food", "song", "movie", "book", "animal"]

# Real countries, things this model was never taught.
UNTAUGHT = (["what is the population of {x}", "how many people live in {x}", "who is the president of {x}",
             "who leads {x}", "how big is {x}", "what language do people speak in {x}",
             "what is the national dish of {x}", "how far is {x}", "who is the prime minister of {x}",
             "who is the queen of {x}", "what is the biggest city in {x}", "what is the highest mountain in {x}",
             "what is the longest river in {x}", "what colors are on the flag of {x}", "what is the national sport of {x}",
             "what is the national flower of {x}", "what is the anthem of {x}", "what religion is {x}",
             "what is the weather like in {x}", "what time is it in {x}", "what is the phone code of {x}",
             "when was {x} founded", "how old is {x}", "what is {x} famous for", "what food is {x} known for",
             "how many cities does {x} have", "what is the national bird of {x}", "what is the motto of {x}",
             "who founded {x}", "what do people eat in {x}", "how hot is {x}", "how cold is {x} in winter"],
            ["what is the national animal of {x}", "what is the area of {x}",
             "who is the king of {x}", "what is the tallest building in {x}"])
OUT_OF_SCOPE = (["what is the capital of the moon", "what is the capital of mars", "what is the capital of venus",
                 "what is the capital of saturn", "what is the capital of the sun", "what is the capital of neptune",
                 "what is the capital of space", "who lives on mars", "what is the best book", "what is the best food",
                 "what is the best color", "who is the best footballer", "what is the best computer",
                 "what is the meaning of life", "what is the price of gold today",
                 "who will be the next president", "how do i fix my car", "what is the best movie",
                 "what is the stock price of apple", "what will the weather be next week",
                 "how many stars are in the sky", "what is the last digit of pi",
                 "who is the best singer", "what should i cook tonight", "is god real",
                 "what is 1234 times 5678", "what is 47 plus 86", "what is 99 times 99"],
                ["what is the capital of jupiter", "what is the best song ever", "what is 333 plus 444",
                 "how many grains of sand are on earth", "who is the richest person right now"])

_SYLLABLES = ["ka", "lo", "mi", "zu", "ra", "ten", "bor", "vi", "dal", "sha", "nor", "qua", "pel",
              "ri", "zan", "tor", "mel", "gu", "fen", "ox", "lar", "dri", "sto", "ven", "bel", "ku",
              "ta", "mo", "si", "pa", "gre", "hu", "na", "ber", "co", "le", "do", "ma", "yu", "wen"]
_ENDINGS = ["ia", "land", "stan", "ova", "ania", "o", "ar", "ia", "esh", "ia", "istan", "ea", "ay",
            "ana", "uay", "ica", "on", "ines", "ad", "ium"]


def _fake_names(rng, n, real):
    names = set()
    while len(names) < n:
        name = "".join(rng.choice(_SYLLABLES) for _ in range(rng.randint(1, 2))) + rng.choice(_ENDINGS)
        name = name.capitalize()
        if name.lower() not in real:
            names.add(name)
    return sorted(names)


def _real_words():
    words = set()
    for country, capital, _ in facts.COUNTRIES:
        for n in _country_names(country) + [capital]:
            words.add(n.lower().removeprefix("the "))
    for state, capital in facts.US_STATES:
        words.update([state.lower(), capital.lower()])
    for element, _, _ in facts.ELEMENTS:
        words.add(element)
    return words


class Unknowns:
    """Questions answered "I don't know.", train or test kinds."""

    def __init__(self, split):
        i = 0 if split == "train" else 1
        rng = random.Random(1964)
        real = _real_words()
        fakes = _fake_names(rng, 4000, real)
        rng.shuffle(fakes)
        # Disjoint: 3,500 to train with, the rest to test.
        self.fakes = fakes[:3500] if i == 0 else fakes[3500:]
        self.i = i

    def sample(self, rng):
        i, kind = self.i, rng.random()
        if kind < 0.45:
            t = rng.choice(PERSONAL[i])
            return t.format(item=rng.choice(ITEMS[i]), place=rng.choice(PLACES[i]), thing=rng.choice(THINGS[i]),
                            relation=rng.choice(RELATIONS[i]), meal=rng.choice(MEALS), event=rng.choice(EVENTS),
                            category=rng.choice(CATEGORIES))
        if kind < 0.75:
            # A made-up name, asked as a real one is.
            x = rng.choice(self.fakes)
            templates = rng.choice([CAPITAL[0], CONTINENT[0], CURRENCY[0], CAPITAL_OF[0]] if i == 0
                                   else [CAPITAL[0] + CAPITAL[1], CONTINENT[0], CURRENCY[0]])
            if rng.random() < 0.25:
                x, templates = x.lower() + "ium", SYMBOL[0]
            elif rng.random() < 0.15:
                x, templates = x.lower(), YOUNG[0]
            elif rng.random() < 0.15:
                return rng.choice(["who wrote {x}", "who painted {x}", "who is {x}", "who invented {x}"]).format(
                    x=("the " if rng.random() < 0.5 else "") + x.lower() + rng.choice(["", " and the " + rng.choice(self.fakes).lower()]))
            return rng.choice(templates).format(x=x)
        if kind < 0.9:
            country = rng.choice(facts.COUNTRIES)[0]
            return rng.choice(UNTAUGHT[i]).format(x=rng.choice(_country_names(country)))
        return rng.choice(OUT_OF_SCOPE[i])


# ---- how a question is typed ---------------------------------------------------


def typed(question, rng):
    """As someone might type it: all lowercase, or with capitals where they
    belong (the names come capitalized from the tables), with or without a
    question mark."""
    if rng.random() < 0.35:
        question = question.lower()
    elif rng.random() < 0.7:
        question = question[0].upper() + question[1:]
    if rng.random() < 0.6 and not question.endswith(("please",)):
        question += "?"
    return question


def wrap(question, rng, split="train"):
    return rng.choice(WRAP[0 if split == "train" else 1]).format(q=question)


class Data:
    def __init__(self):
        self.facts = known_facts()
        self.unknown_train = Unknowns("train")
        self.unknown_test = Unknowns("test")

    def sample(self, rng):
        """A training example: (question as typed, answer)."""
        if rng.random() < 0.62:
            fact = rng.choice(self.facts)
            return typed(wrap(rng.choice(fact.train), rng), rng), fact.answer
        return typed(wrap(self.unknown_train.sample(rng), rng), rng), IDK

    def test_sets(self):
        """Fixed sets of (question, answer):
        seen      each fact, asked as in training
        unseen    each fact, asked in a held-out way
        unknown   held-out questions it can't answer, in held-out wording"""
        rng = random.Random(42)
        seen = [(typed(rng.choice(f.train), rng), f.answer) for f in self.facts]
        unseen = []
        for f in self.facts:
            q = rng.choice(f.test)
            if f.test == f.train:  # one-off facts: a held-out wrapper instead
                q = wrap(q, rng, "test")
            unseen.append((typed(q, rng), f.answer))
        unknown = [(typed(self.unknown_test.sample(rng), rng), IDK) for _ in range(500)]
        return {"seen": seen, "unseen": unseen, "unknown": unknown}


if __name__ == "__main__":
    import sys

    d = Data()
    if len(sys.argv) == 3 and sys.argv[1] == "--tsv":
        # The test sets for tool/'s ask: set, question, answer.
        with open(sys.argv[2], "w") as f:
            for name, items in d.test_sets().items():
                for q, a in items:
                    f.write(f"{name}\t{q}\t{a}\n")
    else:
        rng = random.Random(1)
        print(len(d.facts), "facts")
        for _ in range(25):
            print(d.sample(rng))
        for name, items in d.test_sets().items():
            print(name, len(items), items[:4])
