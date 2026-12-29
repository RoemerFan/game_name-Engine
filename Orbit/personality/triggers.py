from personality.reactions import get_reaction


def check_message(message: str):
    # Vordefinierte Reaktionen haben Vorrang
    response = get_reaction(message)

    if response:
        return response

    return None
