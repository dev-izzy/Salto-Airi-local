import io, sys, wave
from http.server import BaseHTTPRequestHandler, HTTPServer
import numpy as np
import whisper  # pacote openai-whisper: o modelo vem dos servidores da OpenAI

print("Carregando o modelo de voz...", flush=True)
model = whisper.load_model("small", device="cpu")

class H(BaseHTTPRequestHandler):
    def do_POST(self):
        data = self.rfile.read(int(self.headers["Content-Length"]))
        with wave.open(io.BytesIO(data)) as w:  # o app envia WAV mono 16 kHz, 16 bits
            pcm = w.readframes(w.getnframes())
        audio = np.frombuffer(pcm, np.int16).astype(np.float32) / 32768.0
        r = model.transcribe(audio, language="pt", beam_size=3, fp16=False,
                             condition_on_previous_text=False)
        text = " ".join(s["text"].strip() for s in r["segments"]
                        if s["no_speech_prob"] < 0.6).strip()
        self.send_response(200); self.end_headers(); self.wfile.write(text.encode("utf-8"))
    def log_message(self, *a): pass

if "--baixar" not in sys.argv:
    server = HTTPServer(("127.0.0.1", 8765), H)
    print("Pronto! Pode abrir a Airi.", flush=True)
    server.serve_forever()
