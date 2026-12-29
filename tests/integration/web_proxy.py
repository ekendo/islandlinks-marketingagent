"""Serve the production web bundle for browser tests when Docker is unavailable."""
import argparse
from functools import partial
from http.server import SimpleHTTPRequestHandler, ThreadingHTTPServer
from urllib.error import HTTPError
from urllib.request import Request, urlopen


class Handler(SimpleHTTPRequestHandler):
    def do_GET(self):
        if self.path.startswith(("/api/", "/health", "/ready")):
            self.forward()
        else:
            super().do_GET()

    def do_POST(self):
        self.forward()

    def do_PUT(self):
        self.forward()

    def forward(self):
        size = int(self.headers.get("Content-Length", 0))
        body = self.rfile.read(size) if size else None
        upstream = Request("http://127.0.0.1:5088" + self.path, data=body, method=self.command,
                           headers={key: self.headers[key] for key in ("Content-Type", "X-MarketingAgent-Local")
                                    if key in self.headers})
        try:
            response = urlopen(upstream, timeout=35)
        except HTTPError as error:
            response = error
        with response:
            payload = response.read()
            self.send_response(response.status)
            for header in ("Content-Type", "Content-Disposition"):
                if header in response.headers:
                    self.send_header(header, response.headers[header])
            self.send_header("Content-Length", str(len(payload)))
            self.end_headers()
            self.wfile.write(payload)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("bundle")
    args = parser.parse_args()
    with ThreadingHTTPServer(("127.0.0.1", 5089), partial(Handler, directory=args.bundle)) as server:
        server.serve_forever()
