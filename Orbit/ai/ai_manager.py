from ai.groq_client import OrbitAI as GroqOrbitAI
from ai.local_responses import generate_local_response
from config import AI_PROVIDER, MAX_HISTORY


class OrbitAI:
    def __init__(self):
        self.histories = {}
        self.max_history = MAX_HISTORY
        self.provider = AI_PROVIDER
        self.groq_ai = None

        if self.provider == "groq":
            try:
                self.groq_ai = GroqOrbitAI()
                self.groq_ai.max_history = self.max_history
                print(f"[AI_MANAGER] Groq aktiv mit Modell: {self.groq_ai.model}")
            except RuntimeError as exc:
                print(f"[AI_MANAGER] Fallback auf lokal: {exc}")
                self.groq_ai = None
        else:
            print(f"[AI_MANAGER] Provider '{self.provider}' -> nutze lokale Antworten")

    async def generate_response(self, channel_id, username, message):
        print(
            f"[AI_MANAGER] channel={channel_id} user={username} "
            f"groq_active={self.groq_ai is not None} msg={message!r}"
        )

        if self.groq_ai is not None:
            return await self.groq_ai.generate_response(channel_id, username, message)

        if channel_id not in self.histories:
            self.histories[channel_id] = []

        history = self.histories[channel_id]
        history.append({"username": username, "message": message})
        history[:] = history[-self.max_history:]
        return await generate_local_response(username, message, history)