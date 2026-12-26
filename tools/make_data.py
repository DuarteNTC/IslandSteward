"""Trim the Island Sanctuary knowledge file into the data file that the plugin embeds.

  python make_data.py <island-data.json> <output.json>
"""
import json
import sys

src = json.load(open(sys.argv[1], encoding="utf-8"))
sources = {}
for node in src["nodeTypes"]:
    for item in node["drops"]:
        sources.setdefault(item, []).append(node["name"])

gather = {g["name"]: g for g in src["gatherItems"]}
crops = {c["crop"] for c in src["crops"]}
data = {
    "RankExp": src["rankExpToNext"],
    "Items": [{"Row": p["row"], "Id": p["itemId"], "Name": p["name"], "Rank": gather.get(p["name"], {}).get("rank") or 0,
               "Tool": gather.get(p["name"], {}).get("tool"), "Cave": gather.get(p["name"], {}).get("cave", False),
               "Nodes": sources.get(p["name"], [])} for p in src["pouch"]],
    "Tools": [{"Key": r["keyItem"], "Recipe": r["row"], "Id": r["itemId"], "Name": r["name"], "Rank": r["rank"], "Exp": r["exp"],
               "Materials": dict(r["mats"])} for r in src["recipes"] if r["keyItem"]],
    "Buildings": [{"Type": b["type"], "Level": b["level"], "Name": b["name"], "Rank": b["rank"], "Hours": b["hours"],
                   "FastRank": (b["hoursOnceRank"] or {}).get("rank", 0), "FastHours": (b["hoursOnceRank"] or {}).get("hours", 0),
                   # Cabin IV: the wiki gives 5,225 and 7,500. The lower one is used until the game shows the real number.
                   "Exp": b["exp"] or 5225, "Materials": b["mats"]} for b in src["buildings"]],
    "Landmarks": [{"Id": m["row"], "Name": m["name"], "Rank": m["rank"], "NeedsPermit": m["needsPermit"], "Materials": m["mats"]}
                  for m in src["landmarks"]],
    "Expeditions": [{"Id": e["id"], "Name": e["name"], "Rare": e["rare"]} for e in src["expeditions"]],
    "VisionSteps": [{"Row": v["progress"], "Vision": v["vision"], "Objective": v["objective"]} for v in src["visionSteps"]],
    "Crops": {str(c["row"]): c["crop"] for c in src["crops"]},
    "Animals": {str(a["row"]): a["name"] for a in src["animals"]},
}
assert len(data["Tools"]) == 19 and len(data["Buildings"]) == 15 and len(crops) == 20
with open(sys.argv[2], "w", encoding="utf-8", newline="\n") as f:
    json.dump(data, f, ensure_ascii=False, indent=1)
print({k: len(v) for k, v in data.items()})
