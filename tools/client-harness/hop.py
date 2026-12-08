import json, math, subprocess, sys, time, urllib.request
hero, cl, tx, ty, tz = sys.argv[1], sys.argv[2], float(sys.argv[3]), float(sys.argv[4]), float(sys.argv[5])
def st():
    return json.load(urllib.request.urlopen(f"http://127.0.0.1:8083/debug/pilot?name={hero}"))
w0 = st()["player"]["world"]
for i in range(int(sys.argv[6]) if len(sys.argv) > 6 else 12):
    p = st()["player"]
    if p["world"] != w0:
        print("now in", p["world"]); break
    dx, dy, dz = tx - p["x"], ty - p["y"], tz - p["z"]
    sx, sy = 640 - 9.08 * dx + 8.31 * dy, 345 + 4.42 * dx + 5.25 * dy - 9 * dz
    vx, vy = sx - 640, sy - 345; n = math.hypot(vx, vy)
    k = min(1.0, 230 / n) if n else 1
    cx, cy = 640 + vx * k, 345 + vy * k
    subprocess.run(["tools/d3c", cl, "click", str(round(cx)), str(round(cy))])
    time.sleep(2.5)
    q = st()["player"]
    print(i, round(q["x"]), round(q["y"]), round(q["z"]), "->", round(cx), round(cy), "d=%.0f" % math.hypot(tx - q["x"], ty - q["y"]))
