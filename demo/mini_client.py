"""Свой клиент для Chess Arena на Python: бот, который ходит наугад.

Ему не нужны ни библиотеки, ни знание правил шахмат — хватает протокола (docs/protocol.md):

    python3 demo/mini_client.py K7QX [http://localhost:5080]
"""
import json
import random
import sys
import urllib.error
import urllib.request


def post(url, body=None, token=None):
    headers = {"Content-Type": "application/json"}
    if token:
        headers["Authorization"] = f"Bearer {token}"
    request = urllib.request.Request(url, json.dumps(body or {}).encode(), headers, method="POST")
    with urllib.request.urlopen(request) as response:
        return json.load(response)


def play(server, game_id, name="python"):
    api = f"{server}/api/v1"
    token = post(f"{api}/players", {"name": name})["token"]
    color = post(f"{api}/games/{game_id}/join", token=token)["color"]

    with urllib.request.urlopen(f"{api}/games/{game_id}/events") as events:
        for line in events:
            if not line.startswith(b"data:"):
                continue
            game = json.loads(line[len(b"data:"):])  # в каждом событии — партия целиком
            if game["status"] == "active" and game["turn"] == color:
                move = {"move": random.choice(game["legalMoves"]), "version": game["version"]}
                try:
                    post(f"{api}/games/{game_id}/moves", move, token)
                except urllib.error.HTTPError as error:
                    if error.code != 409:  # 409: партия уже изменилась, новое состояние придёт событием
                        raise
    return game


if __name__ == "__main__":
    result = play(sys.argv[2] if len(sys.argv) > 2 else "http://localhost:5080", sys.argv[1])
    print(" ".join(result["moves"]))
    print(result["result"])
