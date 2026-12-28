"""Makes IslandSteward/Data/animals.json from the island-sanctuary skill's island-data.json.

python make_animals.py <island-data.json> <animals.json>
"""
import json
import sys

# Their places on the map lie next to the nodes of the Mountain Hollow and the Mother Lode.
CAVE = {34, 37, 43}

with open(sys.argv[1], encoding="utf-8") as f:
    animals = json.load(f)["animals"]
result = [{
    "Row": a["row"], "Base": a["bnpcBase"], "Name": a["name"], "Size": a["size"], "Leaving": a["leaving"], "Bonus": a["bonusLeaving"], "MapX": a["mapX"], "MapY": a["mapY"],
    "Time": a["time"], "Weather": a["weather"], "Cave": a["row"] in CAVE,
} for a in animals]
with open(sys.argv[2], "w", encoding="utf-8", newline="\n") as f:
    json.dump(result, f, ensure_ascii=False, indent=1)
