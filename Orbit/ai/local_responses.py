import random


RESPONSES = {
    "greeting": [
        "Hii! Was gibt's? :blush:",
        "Hallo! Ich bin ganz Ohr.",
        "Da bin ich! Was machen wir?",
        "Hey! Irgendetwas Interessantes passiert?"
    ],

    "technology": [
        "Technik ist faszinierend. Besonders, wenn sie funktioniert.",
        "Darüber könnte ich mich tatsächlich länger unterhalten.",
        "Interessantes Thema! Wie bist du darauf gekommen?"
    ],

    "space": [
        "Raumfahrt! Jetzt wird es interessant. :rocket:",
        "Ich frage mich ja, wie viele Server gerade irgendwo im Weltraum stehen könnten.",
        "Das Universum ist schon ziemlich beeindruckend."
    ],

    "default": [
        "Interessant! Erzähl mir mehr davon.",
        "Hm, darüber muss ich kurz nachdenken.",
        "Das klingt spannend. :eyes:",
        "Ich bin mir noch nicht ganz sicher, was ich davon halten soll.",
        "Und wie geht es dann weiter?"
    ]
}


async def generate_local_response(username, message, history):

    text = message.lower()

    if any(word in text for word in ["hallo", "hi", "hey", "moin"]):
        category = "greeting"

    elif any(word in text for word in [
        "computer", "technik", "programmieren", "python", "pc"
    ]):
        category = "technology"

    elif any(word in text for word in [
        "weltraum", "rakete", "space", "planet", "mars"
    ]):
        category = "space"

    else:
        category = "default"

    return random.choice(RESPONSES[category])