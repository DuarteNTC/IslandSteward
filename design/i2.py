from icons2 import ICONS,svg200
from lib import page
import inspect,json
T=["The otter on the beach in its flower shirt","The cat in its overalls, with a sprout","Both of them on holiday at sunset","The otter's hat, left on the sand","A lazy day in the swim ring"]
fr=lambda i,s,r,l="":f'<span style="width: {s}px; height: {s}px; border-radius: {r}px; overflow: hidden; display: block; flex: none">{svg200(i,s,l)}</span>'
c="".join(f'<div style="display: flex; flex-direction: column; gap: 12px"><div style="display: flex; align-items: flex-end; gap: 16px">{fr(i,176,38,n)}{fr(i,64,14)}{fr(i,32,7)}</div><div><div style="font-size: 18px; line-height: 24px; font-weight: 800">{i+1}. {n}</div><div style="font-size: 15px; line-height: 20px; font-weight: 500; color: #48604f">{T[i]}</div></div></div>' for i,(n,_) in enumerate(ICONS))
body=f'<div style="height: 100%; box-sizing: border-box; padding: 36px 40px; background: #ffffff; color: #173a26; display: flex; flex-direction: column; gap: 26px"><h1 style="margin: 0; font-size: 32px; line-height: 38px; font-weight: 900">Island holiday icons</h1><div style="display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); gap: 30px 20px">{c}</div></div>'
print(inspect.signature(page))
import re; src=open("art.py",encoding="utf-8").read()
print([l[:200] for l in src.splitlines() if "page(" in l])
open("body2.txt","w",encoding="utf-8").write(body)
page("IconPlugin2","New plugin icon ideas","Nunito:wght@500;800;900","Nunito, 'Segoe UI', sans-serif",1060,600,body)
p="canvas/project/canvas.json"; d=json.load(open(p))
d["createdOnFiles"]={"v":1,"at":"2026-12-26T22:28:45Z"}  # as the live file has it
d["boards"]["IconPlugin2.dc.html"]=dict(x=0,y=2690,w=1060,h=600,title="New plugin icon ideas")
if "IconPlugin2.dc.html" not in d["order"]: d["order"].append("IconPlugin2.dc.html")
json.dump(d,open(p,"w"),indent=1); print(json.dumps(d)[:300], d["order"], d["notes"], d["pages"])
