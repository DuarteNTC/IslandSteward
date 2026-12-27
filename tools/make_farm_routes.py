"""Makes IslandSteward/Data/farm-routes.json: every route of Explorer's Icebox and its way to the export shop, point by point.

python make_farm_routes.py <CustomRoutes.yaml> <farm-routes.json>     (needs PyYAML)

CustomRoutes.yaml comes from https://github.com/LeontopodiumNivale14/Explorers-Icebox (AGPL-3.0), ExplorersIcebox/Routes.
"""
import json
import re
import sys

import yaml

# Icebox numbers its routes. The first two names here are the cards on the farm page, the others are in its list.
NAMES = {
    7: "On the ground", 18: "By flying",
    0: "Islefish, Clam, Laver, Squid", 1: "Islewort, Popoto, Parsnip", 2: "Sugarcane, Vine", 3: "Tinsand, Sand, Marble, Limestone",
    4: "Apple, Beehive Chip", 5: "Palm Leaf, Palm Log, Coconut", 6: "Cotton", 8: "Marble, Limestone", 9: "Branch, Log, Resin",
    10: "Copper Ore, Mythril Ore", 11: "Wood Opal, Sap, Log", 12: "Hemp", 13: "Multicolored Isleblooms, Quartz", 14: "Iron Ore",
    15: "Jellyfish, Coral, Laver, Squid", 16: "Rock Salt", 17: "Leucogranite", 19: "Coal, Shale, Glimshroom", 20: "Effervescent Water",
    21: "Gold Ore, Hawk's Eye Sand, Crystal", 22: "Cabbage", 23: "Pumpkin",
}


def points(entry):
    return [{"X": p["x"], "Y": p["y"], "Z": p["z"]} for p in entry["waypoints"]]


def way(name, entry, stops):
    return {"Name": name, "Ride": entry["mount"], "Fly": entry["fly"], "Start": points(entry), "Stops": stops}


with open(sys.argv[1], encoding="utf-8-sig") as f:
    everything = yaml.safe_load(f)
source = {int(re.match(r"\d+", title)[0]): route for title, route in everything["routes"].items()}
assert source.keys() == NAMES.keys(), "Icebox has other routes now"
result = []
for number, name in NAMES.items():
    (start,) = source[number]["baseToLocation"]
    # The game's object id is the layout id with a type in front. 0 is a place to pass on the way.
    result.append(way(name, start, [
        {"Node": e["targetId"] & 0xFFFFFFFF, "Type": e["name"] if e["targetId"] else "", "Ride": e["mount"], "Fly": e["fly"], "Points": points(e)}
        for e in source[number]["routeWaypoints"]]))
result.append({"Name": "Export shop", "Ride": False, "Fly": False, "Start": points(everything["baseRoutes"]["Base -> Shopkeep"]), "Stops": []})
with open(sys.argv[2], "w", encoding="utf-8", newline="\n") as f:
    f.write("[\n" + ",\n".join(
        json.dumps({k: v for k, v in r.items() if k != "Stops"})[:-1] + ', "Stops": [' + ",".join("\n  " + json.dumps(s) for s in r["Stops"]) + "]}" for r in result) + "\n]\n")
