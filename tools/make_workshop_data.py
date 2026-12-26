"""Make the workshop and map data files that the plugin embeds.

  python make_workshop_data.py <island-data.json> <MJICraftworksPopularity.txt> <allCraftPeaks.csv> <output folder>

The popularity table comes from the game files. The supply peaks are facts about the game's 100-season rotation,
recorded by the Overseas Casuals community (github.com/Overseas-Casuals/recs-bot-java, allCraftPeaks.csv).
"""
import csv
import json
import re
import sys

src = json.load(open(sys.argv[1], encoding="utf-8"))
crafts = sorted(src["crafts"], key=lambda c: c["row"])
assert [c["row"] for c in crafts] == list(range(1, 82))
themes = sorted({t for c in crafts for t in c["themes"]})

popularity = []
for line in open(sys.argv[2], encoding="utf-8"):
    popularity.append("".join(re.findall(r"#(\d+)", line)[1:82]))
assert len(popularity) == 100 and all(len(p) == 81 and set(p) <= set("1234") for p in popularity)

weeks = {}
for row in csv.DictReader(open(sys.argv[3], encoding="utf-8")):
    weeks.setdefault(int(row["week"]), {})[int(row["item_id"])] = (row["c4 peak"], int(row["pop"]))
assert sorted(weeks) == list(range(59, 159))
seasons = []
for week in range(59, 159):
    items = weeks[week]
    assert sorted(items) == list(range(1, 82)) and len({p for _, p in items.values()}) == 1
    peaks = "".join(items[i][0] for i in range(1, 82))
    assert re.fullmatch("([2-7][SW]){81}", peaks)
    seasons.append({"Popularity": items[1][1], "Peaks": peaks})

workshop = {
    "Themes": themes,
    "Crafts": [{"Row": c["row"], "Id": c["itemId"], "Name": c["name"].replace("Isleworks ", ""), "Hours": c["hours"], "Rank": c["rank"],
                "Value": c["value"], "Themes": [themes.index(t) for t in c["themes"]], "Materials": c["mats"]} for c in crafts],
    "Prices": {e["item"]: e["value"] for e in src["exportValues"] if e["currency"] == "Seafarer's Cowrie"},
    "Crops": [{"Row": c["row"], "Crop": c["crop"], "Seed": c["seed"], "SeedId": c["seedId"], "Rank": c["rank"], "Bought": c["bought"]} for c in src["crops"]],
    "Leavings": {str(a["row"]): a["leaving"] for a in src["animals"]},
    "PopularityRows": popularity,
    "Seasons": seasons,
}
under_water = {n["name"] for n in src["nodeTypes"] if n["underwater"]}
places = {
    "NodeTypes": [{"Name": n["name"], "Items": n["drops"], "Dive": n["name"] in under_water, "Fly": n["name"] == "Multicolored Isleblooms", "Cave": n["cave"]}
                  for n in src["nodeTypes"]],
    "Nodes": [{"Id": n["id"], "Type": n["type"], "X": n["x"], "Y": n["y"], "Z": n["z"]} for n in src["nodes"]],
    "Npcs": [{"Id": n["baseId"], "Name": n["name"], "X": n["x"], "Y": n["y"], "Z": n["z"]} for n in src["npcs"]],
}
known = {i["name"] for i in src["pouch"]}
assert all(m in known for c in crafts for m in c["mats"])
for name, data in (("workshop", workshop), ("places", places)):
    with open(f"{sys.argv[4]}/{name}.json", "w", encoding="utf-8", newline="\n") as f:
        json.dump(data, f, ensure_ascii=False, separators=(",", ":"))
    print(name, {k: len(v) for k, v in data.items()})
