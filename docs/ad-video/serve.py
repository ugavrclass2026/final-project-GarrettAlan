"""Serves the ad-card editor and saves what it sends back.

Run from anywhere:  python project-website/ad-video/serve.py
Then open:          http://localhost:8765/editor.html

The editor saves the card text to cards.json (next to this file) as you type,
and "Export PNGs" writes every card to png/ (old PNGs there are replaced).
"""
import http.server
import json
import pathlib
import re
import sys
import urllib.parse

ROOT = pathlib.Path(__file__).resolve().parent
PNG_DIR = ROOT / "png"
PORT = int(sys.argv[1]) if len(sys.argv) > 1 else 8765


class Handler(http.server.SimpleHTTPRequestHandler):
    def __init__(self, *args, **kwargs):
        super().__init__(*args, directory=str(ROOT), **kwargs)

    def end_headers(self):
        self.send_header("Cache-Control", "no-store")
        super().end_headers()

    def do_POST(self):
        length = int(self.headers.get("Content-Length", 0))
        body = self.rfile.read(length)
        path, _, query = self.path.partition("?")

        if path == "/api/cards":
            data = json.loads(body)
            if not isinstance(data, dict) or not isinstance(data.get("cards"), list):
                return self.send_error(400, "expected {style, cards}")
            text = json.dumps(data, indent=2, ensure_ascii=False) + "\n"
            (ROOT / "cards.json").write_text(text, encoding="utf-8")
        elif path == "/api/clear-png":
            PNG_DIR.mkdir(exist_ok=True)
            for old in PNG_DIR.glob("*.png"):
                old.unlink()
        elif path == "/api/png":
            name = urllib.parse.parse_qs(query).get("name", [""])[0]
            if not re.fullmatch(r"[A-Za-z0-9._-]+\.png", name) or not body.startswith(b"\x89PNG"):
                return self.send_error(400, "bad PNG name or data")
            PNG_DIR.mkdir(exist_ok=True)
            (PNG_DIR / name).write_bytes(body)
        else:
            return self.send_error(404)

        self.send_response(204)
        self.end_headers()

    def log_message(self, fmt, *args):
        if self.command == "POST":
            super().log_message(fmt, *args)


if __name__ == "__main__":
    print(f"Ad-card editor: http://localhost:{PORT}/editor.html  (Ctrl+C to stop)")
    http.server.ThreadingHTTPServer(("127.0.0.1", PORT), Handler).serve_forever()
