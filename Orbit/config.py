import os

BOT_PREFIX = "!"
BOT_STATUS = "beobachtet das Universum"
BOT_NAME = "Orbit"
RESPOND_TO_MENTIONS = True
RESPOND_TO_TRIGGERS = True
MAX_HISTORY = 12

AI_PROVIDER = os.getenv("AI_PROVIDER", "groq").lower()
GROQ_MODEL = os.getenv("GROQ_MODEL", "qwen/qwen3.8-27b")