import sqlite3


class OrbitDatabase:

    def init(self, path="orbit.db"):
        self.connection = sqlite3.connect(path)
        self.create_tables()

    def create_tables(self):

        cursor = self.connection.cursor()

        cursor.execute("""
            CREATE TABLE IF NOT EXISTS memories (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                user_id TEXT,
                memory TEXT,
                created_at TIMESTAMP DEFAULT CURRENT_TIMESTAMP
            )
        """)

        self.connection.commit()

    def save_memory(self, user_id, memory):

        cursor = self.connection.cursor()

        cursor.execute("""
            INSERT INTO memories (user_id, memory)
            VALUES (?, ?)
        """, (str(user_id), memory))

        self.connection.commit()

    def get_memories(self, user_id):

        cursor = self.connection.cursor()

        cursor.execute("""
            SELECT memory FROM memories
            WHERE user_id = ?
            ORDER BY created_at DESC
        """, (str(user_id),))

        return [row[0] for row in cursor.fetchall()]
