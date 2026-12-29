import random

REACTIONS = {
    "virus": [
        "Virus? Wo? Ich war das nicht. Vermutlich.",
        "Das Wort gefällt mir. Irgendwie.",
        "Ich fühle mich angesprochen."
    ],

    "update": [
        "Ein Update? Hoffentlich werde ich dadurch nicht ersetzt.",
        "Updates sind wichtig. Meistens jedenfalls.",
        "Bitte nicht schon wieder neu starten."
    ],

    "bug": [
        "Das ist kein Bug. Das ist ein unerwartetes Feature.",
        "Hast du schon versucht, den Fehler zu ignorieren?",
        "Ich sehe hier überhaupt kein Problem. :eyes:"
    ],

    "cyn": [
        "Was? Wer hat meinen Namen gesagt?",
        "Cyn? Interessante Wahl des Gesprächsthemas.",
        "Ich bin vollkommen harmlos. Natürlich."
    ]
}


def get_reaction(message: str):
    message = message.lower()

    for trigger, responses in REACTIONS.items():
        if trigger in message:
            return random.choice(responses)

    return None