import os

from google import genai
from google.genai import types

from personality.personality_config import GEMINI_PERSONALITY


class OrbitAI:

    def __init__(self):
        api_key = os.getenv("GEMINI_API_KEY")

        if not api_key:
            raise RuntimeError("Gemini API-Key fehlt!")

        self.client = genai.Client(api_key=api_key)

        # Das Modell lässt sich später in der .env ändern.
        self.model = os.getenv(
            "GEMINI_MODEL",
            "gemini-3.5-flash-lite"
        )

        # Gesprächsverläufe nach Discord-Kanal
        self.histories = {}

        # Maximale Anzahl gespeicherter Nachrichten
        self.max_history = 12

    async def generate_response(self, channel_id, username, message):

        if channel_id not in self.histories:
            self.histories[channel_id] = []

        history = self.histories[channel_id]

        # Neue Nachricht hinzufügen
        history.append(f"{username}: {message}")

        # Alten Gesprächsverlauf begrenzen
        history[:] = history[-self.max_history:]

        conversation = "\n".join(history)

        response = await self.client.aio.models.generate_content(
            model=self.model,
            contents=conversation,
            config=types.GenerateContentConfig(
                system_instruction=GEMINI_PERSONALITY,
                temperature=0.9,
                max_output_tokens=500
            )
        )

        answer = response.text

        if not answer:
            return "Moment, ich muss kurz nachdenken ..."

        # Antwort ebenfalls im Verlauf speichern
        history.append(f"Orbit: {answer}")
        history[:] = history[-self.max_history:]

        return answer
