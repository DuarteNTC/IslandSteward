"""Makes IslandSteward/Data/farm-routes.json: the two EXP routes of Explorer's Icebox and its way to the export shop, point by point.

python make_farm_routes.py <CustomRoutes.yaml> <farm-routes.json>     (needs PyYAML)

CustomRoutes.yaml comes from https://github.com/LeontopodiumNivale14/Explorers-Icebox (AGPL-3.0), ExplorersIcebox/Routes.
"""
import json
import sys

import yaml

ROUTES = {"On the ground": "7: Clay/Sand [Ground XP Route]", "By flying": "18: Quartz [Mountain XP Loop]"}


def points(entry):
    return [{"X": p["x"], "Y": p["y"], "Z": p["z"]} for p in entry["waypoints"]]


with open(sys.argv[1], encoding="utf-8-sig") as f:
    everything = yaml.safe_load(f)
source = everything["routes"]
result = []
for name, title in ROUTES.items():
    (start,) = source[title]["baseToLocation"]
    result.append({
        "Name": name, "Fly": start["fly"], "Start": points(start),
        # The game's object id is the layout id with a type in front. 0 is a place to pass on the way.
        "Stops": [{"Node": e["targetId"] & 0xFFFFFFFF, "Ride": e["mount"], "Points": points(e)} for e in source[title]["routeWaypoints"]],
    })
result.append({"Name": "Export shop", "Fly": False, "Start": points(everything["baseRoutes"]["Base -> Shopkeep"]), "Stops": []})
with open(sys.argv[2], "w", encoding="utf-8", newline="\n") as f:
    json.dump(result, f, indent=1)
