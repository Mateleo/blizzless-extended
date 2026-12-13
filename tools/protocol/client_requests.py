"""List the game messages a 2.8.0.99920 client sends and where the server routes each one.

    python -I client_requests.py "<Diablo III>/x64/Diablo III64.exe" <server>/src/DiIiS-NA

The client's receive dispatcher is a jump table over opcodes 2-559 (RVA 0x5ba910); an opcode that falls to the
default case (0x5ba5e1) is one the client never receives, so one it sends. For each such opcode this prints its
name in Opcodes.cs (the 2.7.4 region, which the server uses), the message classes registered for it with their
consumer, where GameClient routes it and whether that consumer has a branch for it:

    <opcode> <name> <class>-><route>:H|NOHANDLER ...   or   <opcode> <name> NOCLASS

H means a branch names the opcode or the class (without an Id filter for another opcode). It is a source check,
not a test: docs/client-message-coverage.md records what was run. Addresses are for 2.8.0.99920 only.
"""
import os, re, struct, sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from pe import PE

TABLE_RVA, DEFAULT_CASE, FIRST = 0x5ba910, 0x5ba5e1, 2


def client_sent(exe):
    p = PE(exe)
    table = p.va_to_off(0x140000000 + TABLE_RVA)
    return sorted(i + FIRST for i in range(558) if struct.unpack_from("<I", p.data, table + 4 * i)[0] == DEFAULT_CASE)


def read_sources(gs):
    src = {}
    for dp, _, fs in os.walk(gs):
        for f in fs:
            if f.endswith(".cs"):
                src[os.path.join(dp, f)] = open(os.path.join(dp, f), encoding="utf-8-sig", errors="replace").read()
    return src


def body(text, signature):
    i = text.index(signature); j = text.index("{", i); depth = 0
    for k in range(j, len(text)):
        depth += {"{": 1, "}": -1}.get(text[k], 0)
        if depth == 0:
            return text[j:k]


def main(exe, root):
    gs = os.path.join(root, "D3-GameServer")
    src = read_sources(gs)
    get = lambda rel: src[os.path.join(gs, rel)]

    opcodes = get("MessageSystem/Opcodes.cs")
    names = {}
    for m in re.finditer(r"^\s*(\w+)\s*=\s*(\d+)\s*,", opcodes[opcodes.index("#region 2.7.4"):], re.M):
        names.setdefault(int(m.group(2)), []).append(m.group(1))

    classes = {}
    for path, text in src.items():
        if path.endswith("Opcodes.cs"): continue
        text = re.sub(r"//[^\n]*", "", text)
        for m in re.finditer(r"\[Message\(", text):
            depth, i = 1, m.end()
            while depth and i < len(text):
                depth += {"(": 1, ")": -1}.get(text[i], 0); i += 1
            cls = re.match(r"\]\s*(?:\[[^\]]*\]\s*)*(?:(?:public|internal|sealed|partial)\s+)*class\s+(\w+)", text[i:], re.S)
            if cls:
                consumer = re.search(r"Consumers\.(\w+)", text[m.end():i - 1])
                classes[cls.group(1)] = (re.findall(r"Opcodes\.(\w+)", text[m.end():i - 1]), consumer.group(1) if consumer else "None")

    consume = {
        "Player": body(get("GSSystem/PlayerSystem/Player.cs"), "public void Consume(GameClient")
                  + body(get("GSSystem/PlayerSystem/Armory.cs"), "public bool Consume(GameMessage"),
        "Inventory": body(get("GSSystem/PlayerSystem/Inventory.cs"), "public void Consume(GameClient"),
        "Game": body(get("GSSystem/GameSystem/Game.cs"), "public void Consume(GameClient"),
        "Conversations": body(get("GSSystem/PlayerSystem/ConversationManager.cs"), "public void Consume(GameClient"),
        "SelectedNPC": body(get("GSSystem/ActorSystem/InteractiveNPC.cs"), "public void Consume(GameClient"),
        "ClientManager": body(get("ClientSystem/ClientManager.cs"), "public void Consume(GameClient"),
    }
    self_handlers = {}
    for path, text in src.items():
        for m in re.finditer(r"class (\w+)\s*:\s*GameMessage\s*,\s*ISelfHandler", text):
            self_handlers[m.group(1)] = body(text, "public void Handle(GameClient")

    # GameClient's own overrides of the declared consumer
    client = get("ClientSystem/GameClient.cs")
    forced = {}
    for m in re.finditer(r"if \(message\.Id is (?!not)([^\n]*?)\)\s*message\.Consumer = Consumers\.(\w+);", client, re.S):
        for token in re.findall(r"(?:\(int\)Opcodes\.(\w+))|(\d+)", m.group(1)):
            key = token[0] or int(token[1])
            forced[key] = m.group(2)

    for op in client_sent(exe):
        for name in names.get(op, ["?"]):
            routes = []
            for cls, (ops, consumer) in classes.items():
                if name not in ops: continue
                route = forced.get(op, forced.get(name, consumer))
                if route == "None":
                    route = "Self" if cls in self_handlers else "Player"
                if route == "Self":
                    ok = ";" in self_handlers[cls]
                elif route == "Player" and name == "Ping":
                    route, ok = "drop", True
                else:
                    b = consume[route]
                    ok = bool(re.search(r"Opcodes\." + name + r"\b", b)) or \
                        bool(re.search(r"\b(is|case)\s+" + cls + r"\b(?!\s*\{\s*Id)", b))
                routes.append(f"{cls}->{route}:{'H' if ok else 'NOHANDLER'}")
            print(op, name, " ".join(routes) or "NOCLASS")


if __name__ == "__main__":
    main(sys.argv[1], sys.argv[2])
