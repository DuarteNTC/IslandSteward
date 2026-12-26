"""Canvas board with icons3.py."""
from icons3 import ICONS3,svg3
from lib import page
import json
T=["Orange flower shirt, amber sun","Green overalls, amber sun","Both of them at sunset","Amber hat on a night beach","A lazy day in an amber swim ring"]
fr=lambda i,s,r,l="":f'<span style="width: {s}px; height: {s}px; border-radius: {r}px; overflow: hidden; display: block; flex: none">{svg3(i,s,l)}</span>'
c="".join(f'<div style="display: flex; flex-direction: column; gap: 12px"><div style="display: flex; align-items: flex-end; gap: 16px">{fr(i,176,38,n)}{fr(i,64,14)}{fr(i,32,7)}</div><div style="display: flex; align-items: center; gap: 10px; box-sizing: border-box; width: 304px; height: 44px; padding: 0 12px; border-radius: 10px; background: #0e0f10; font-size: 16px; font-weight: 600">{fr(i,28,7)}<span>Island Steward</span></div><div><div style="font-size: 18px; line-height: 24px; font-weight: 600">{i+1}. {n}</div><div style="font-size: 15px; line-height: 20px; color: #b9bab6">{T[i]}</div></div></div>' for i,(n,_) in enumerate(ICONS3))
body=f'<div style="height: 100%; box-sizing: border-box; padding: 36px 40px; background: #17181a; color: #f3f3f1; display: flex; flex-direction: column; gap: 26px"><h1 style="margin: 0; font-size: 30px; line-height: 38px; font-weight: 600">Icons in the dashboard colours</h1><div style="display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); gap: 32px 20px">{c}</div></div>'
page("IconPlugin3","Icons in the dashboard colours","Inter:wght@400;500;600;700","Inter, 'Segoe UI', sans-serif",1060,720,body,link="#ffb02e")
p="canvas/project/canvas.json"; d=json.load(open(p))
d["boards"]["IconPlugin3.dc.html"]=dict(x=1140,y=2690,w=1060,h=720,title="Icons in the dashboard colours")
if "IconPlugin3.dc.html" not in d["order"]: d["order"].append("IconPlugin3.dc.html")
json.dump(d,open(p,"w"),indent=1)
