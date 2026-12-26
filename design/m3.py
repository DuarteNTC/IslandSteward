from lib import *
F="Nunito, 'Segoe UI', sans-serif"
# A trail that climbs from the beach to the summit. Stops are placed on the curve.
stops=[(92,486,"check","#ffd23f","#173a26"),(212,446,"flag","#ffffff","#a02c6d"),(330,470,"wing","#cfe5c6","#4b6a4f"),(446,416,"hammer","#cfe5c6","#4b6a4f"),(436,318,"pick","#cfe5c6","#4b6a4f"),(316,292,"lock","#cfe5c6","#4b6a4f"),(196,262,"lock","#cfe5c6","#4b6a4f")]
names=["3 landmarks","Bathhouse","Fly","Hatchet","Cave","Steel Hammer","Rank 14"]
dots="".join(f'<span style="position: absolute; left: {x-26}px; top: {y-26-170}px; width: 52px; height: 52px; border-radius: 26px; box-sizing: border-box; border: 4px solid {"#ffd23f" if i==1 else "#173a26"}; background: {bg}; color: {fg}; display: flex; align-items: center; justify-content: center">{svg(ic if i<6 else "star",26)}</span>' for i,(x,y,ic,bg,fg) in enumerate(stops))
labs="".join(f'<span style="position: absolute; left: {x-60}px; width: 120px; top: {y+28-170}px; text-align: center; font-size: 15px; line-height: 19px; font-weight: 800; color: #ffffff">{n}</span>' for (x,y,*_),n in zip(stops,names))
def step(ic,bg,t,s,right): return f'''<div style="display: flex; align-items: center; gap: 12px; padding: 10px 0; border-bottom: 1px solid #d3e3cf">{tile(ic,bg,40)}<div style="flex-grow: 1; min-width: 0"><div style="font-size: 17px; line-height: 22px; font-weight: 800">{t}</div><div style="font-size: 15px; line-height: 20px; color: #3f5a47">{s}</div></div>{right}</div>'''
exp=lambda n:f'<span style="font-size: 15px; font-weight: 800; color: #7a5300; background: #ffe58a; border-radius: 10px; padding: 3px 10px; white-space: nowrap">+{n} EXP</span>'
ib=lambda lab,ic:f'<button aria-label="{lab}" style="width: 44px; height: 44px; border: 0; background: transparent; color: #ffffff; display: flex; align-items: center; justify-content: center">{svg(ic,20)}</button>'
body=f'''<div style="height: 100%; display: flex; flex-direction: column; background: #ffffff; color: #173a26">
<div style="height: 48px; padding: 0 8px 0 16px; display: flex; align-items: center; gap: 10px; background: #173a26; color: #ffffff; flex: none">{svg("sprout",22,"#ffd23f")}<span style="font-size: 17px; font-weight: 800; flex-grow: 1">Island Steward</span>{ib("Settings","gear")}{ib("Close","close")}</div>
<div style="background: #23633d; color: #ffffff; padding: 16px 24px 0; flex: none">
<div style="display: flex; justify-content: space-between; align-items: flex-end"><h1 style="margin: 0; font-size: 34px; line-height: 40px; font-weight: 900">Your road to rank 14</h1><span style="font-size: 16px; line-height: 26px">11,097 / 45,500 EXP</span></div>
</div>
<div style="position: relative; height: 372px; background: #23633d; overflow: hidden; flex: none">
<svg width="560" height="372" viewBox="0 170 560 372" aria-hidden="true" style="position: absolute; left: 0; top: 0">
<path d="M0 330c80-60 150-90 210-150 30 40 90 60 140 50 60 30 130 40 210 100v192H0z" fill="#2f7a4c"></path>
<path d="M0 420c120-50 240-20 330-50s150-20 230 10v162H0z" fill="#3b8f58"></path>
<path d="M0 490c100-30 260 0 330-6s160-30 230-10v68H0z" fill="#f2d488"></path>
<path d="M92 486C140 440 180 440 212 446S290 490 330 470s90-10 116-54 20-86-10-98-80-10-120-26-80-40-120-30" stroke="#173a26" stroke-width="16" stroke-linecap="round" fill="none"></path>
<path d="M92 486C140 440 180 440 212 446S290 490 330 470s90-10 116-54 20-86-10-98-80-10-120-26-80-40-120-30" stroke="#ffffff" stroke-width="4" stroke-dasharray="2 12" stroke-linecap="round" fill="none"></path>
<path d="M92 486C140 440 180 440 212 446" stroke="#ffd23f" stroke-width="8" stroke-linecap="round" fill="none"></path>
<path d="M60 372l16-34 16 34zm18 24l16-34 16 34zM506 402l16-34 16 34zm-24-70l14-30 14 30zM130 330l12-26 12 26z" fill="#1c5232"></path>
</svg>{dots}{labs}</div>
<div style="padding: 18px 24px 0; display: flex; flex-direction: column; flex-grow: 1">
<div style="display: flex; gap: 14px; align-items: center; background: #ffe58a; border-radius: 18px; padding: 14px 16px">{tile("flag","#a02c6d",52,r=16)}<div style="flex-grow: 1; min-width: 0"><div style="font-size: 21px; line-height: 26px; font-weight: 900">Next: Boiling Bathhouse</div><div style="font-size: 16px; line-height: 21px">Finished in about 4 hours. I'll tell you when.</div></div><button style="border: 0; border-radius: 14px; height: 48px; padding: 0 18px; background: #173a26; color: #ffffff; font-size: 17px; font-weight: 800; white-space: nowrap">Show me</button></div>
<h2 style="margin: 16px 0 2px; font-size: 18px; line-height: 24px; font-weight: 900">After that</h2>
{step("sprout","#2f7a4c","Finish The Perfect Paradise","Talk to the Felicitous Furball",exp("7,500"))}
{step("wing","#1f66ad","Learn to fly on your island","Quest: The Land, Wind, and Sea",'<span style="font-size: 15px; font-weight: 800; color: #0f4478; background: #d5e8fa; border-radius: 10px; padding: 3px 10px; white-space: nowrap">New: flying</span>')}
{step("star","#c07a00","Finish Passionate Pioneering","You already have the rank for it",exp("10,000"))}
<div style="flex-grow: 1"></div>
<div style="display: flex; gap: 12px; padding: 14px 0 18px"><button style="flex-grow: 1; border: 0; border-radius: 16px; height: 56px; background: #ffd23f; color: #173a26; font-size: 19px; font-weight: 900; display: flex; gap: 10px; align-items: center; justify-content: center">{svg("play",20)}<span>Do today's chores</span></button><button style="border: 2px solid #173a26; border-radius: 16px; height: 56px; padding: 0 20px; background: #ffffff; color: #173a26; font-size: 17px; font-weight: 800">All goals</button></div>
</div></div>'''
page("Quest","Quest trail","Nunito:wght@500;800;900",F,560,900,body,link="#23633d")
