"""A small web app with one report page, drawn by the canvasctl command.

"/" is your page, with the report in a frame. "/report" is the report itself.
Your database connection is in my_database.py; this file never sees it.
"""
import json
import os
import subprocess
import tempfile
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

from my_database import DIALECT, run_query

HERE = os.path.dirname(os.path.abspath(__file__))
RECIPE = os.path.join(HERE, "report.json")
CANVASCTL = os.environ.get("CANVASCTL", "canvasctl")
PORT = int(os.environ.get("PORT", "8000"))

HOME = b"""<!doctype html><meta charset="utf-8"><title>My app</title>
<h1>My app</h1>
<iframe src="/report" sandbox style="width:100%;height:900px;border:1px solid #ccc"></iframe>
"""

# The report page carries no script. These headers keep it that way even if the page is changed later.
REPORT_HEADERS = {
    "Content-Security-Policy": "default-src 'none'; style-src 'unsafe-inline'; img-src data:",
    "X-Content-Type-Options": "nosniff",
    "Cache-Control": "no-store",
}


def canvasctl(*args):
    return subprocess.run([CANVASCTL, *args], capture_output=True, text=True, encoding="utf-8", timeout=60)


def report_html():
    """plan: which queries does the recipe need? Run them on your database. draw: turn the rows into the page."""
    plan = canvasctl("plan", RECIPE, "--dialect", DIALECT)
    if plan.returncode != 0:
        raise RuntimeError(plan.stdout + plan.stderr)
    queries = json.loads(plan.stdout)["queries"]
    rows = {}
    with tempfile.TemporaryDirectory() as folder:
        rows_path = os.path.join(folder, "rows.json")
        page_path = os.path.join(folder, "page.html")
        for _ in range(5):
            for query in queries:
                rows[query["id"]] = run_query(query["sql"])
            with open(rows_path, "w", encoding="utf-8") as f:
                json.dump(rows, f)
            draw = canvasctl("draw", RECIPE, "--rows", rows_path, "--dialect", DIALECT, "--out", page_path)
            if draw.returncode == 0:
                with open(page_path, "rb") as f:
                    return f.read()
            if draw.returncode != 3:  # 3 means: run these queries too, then draw again
                raise RuntimeError(draw.stdout + draw.stderr)
            queries = json.loads(draw.stdout)["queries"]
    raise RuntimeError("The report kept asking for more queries.")


class Handler(BaseHTTPRequestHandler):
    def do_GET(self):
        path = self.path.split("?", 1)[0]
        if path == "/":
            self.send(200, "text/html; charset=utf-8", HOME)
        elif path == "/report":
            # Put your own sign-in check here before the page is returned.
            try:
                page = report_html()
            except Exception as error:  # the details go to the server window, never to the browser
                print("Report failed:", error)
                self.send(500, "text/plain; charset=utf-8", b"The report could not be drawn. See the server window.")
                return
            self.send(200, "text/html; charset=utf-8", page, REPORT_HEADERS)
        else:
            self.send(404, "text/plain; charset=utf-8", b"Not found")

    def send(self, status, content_type, body, headers=None):
        self.send_response(status)
        self.send_header("Content-Type", content_type)
        self.send_header("Content-Length", str(len(body)))
        for name, value in (headers or {}).items():
            self.send_header(name, value)
        self.end_headers()
        self.wfile.write(body)


if __name__ == "__main__":
    # 127.0.0.1: only this computer can open it. Add a sign-in before you let anyone else reach it.
    print(f"Open http://127.0.0.1:{PORT}/  (Ctrl+C stops it)", flush=True)
    ThreadingHTTPServer(("127.0.0.1", PORT), Handler).serve_forever()
