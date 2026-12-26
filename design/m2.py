from lib import *
F="Fredoka, 'Trebuchet MS', sans-serif"
P=[("Animals","paw","#b4561a",212,392,"3","3 of your 4 animals are hungry, and all 4 have something to collect.",["Feed 3 animals with Sweetfeed","Collect 4 leavings"],"Take care of them",""),
("Crops","sprout","#25823b",352,300,"19","19 of 20 plots are empty. The seeds for next week's crafts are in your bag.",["Plant 17 plots now","Gather 2 Popoto Sets, then plant them"],"Plant everything",""),
("Workshops","anvil","#1f66ad",470,408,"1","Workshop 3 can go up to level II, and next week has no crafts yet.",["Upgrade Workshop 3","Fill next week: about 21,800 cowries"],"Upgrade and plan",""),
("Granaries","granary","#8f6400",392,488,"","Both are out collecting and come back in 2 days.",["Granary 1: go for Spruce Logs next","Granary 2: go for Garnets next"],"Send them for these","Costs about 500 cowries"),
("Landmark","flag","#a02c6d",212,250,"","The Boiling Bathhouse is being built. About 4 hours left.",["Come back and finish it","Then talk to the Felicitous Furball"],"Show me where",""),
("Cave","lock","#4b5560",500,196,"","The Mountain Hollow is still closed.",["Finish the Boiling Bathhouse","Craft the Iron Hatchet","Craft the Spelunking Tools"],"Show what I need","")]
data=[dict(name=a,d=I[b],bg=c,x=f"{x}px",y=f"{y}px",badge=n,text=t,jobs=j,go=g,note=o) for a,b,c,x,y,n,t,j,g,o in P]
palm=lambda x,y,s:f'<g transform="translate({x} {y}) scale({s})"><path d="M-3 0c2-12 1-22-3-32l5-1c4 10 5 20 4 33z" fill="#8a5a34"></path><path d="M-4-32c-14-8-24-4-30 6 10-4 20-4 30-6zm0 0c-6-14-18-16-28-10 12 0 20 4 28 10zm0 0c8-13 20-14 28-6-12-1-20 2-28 6zm0 0c14-4 24 2 27 13-8-7-17-11-27-13z" fill="#1f7a3a"></path></g>'
tree=lambda x,y,s=1:f'<g transform="translate({x} {y}) scale({s})"><path d="M-3 0h6v-10h-6z" fill="#7a4d2b"></path><circle cx="0" cy="-20" r="14" fill="#2f8a45"></circle><path d="M0-34a14 14 0 0 1 0 28c6-8 6-20 0-28z" fill="#1f6c35"></path></g>'
hut=lambda x,y,c,s=1:f'<g transform="translate({x} {y}) scale({s})"><path d="M-20 0v-20h40V0z" fill="#fff8ea"></path><path d="M4 0v-20h16V0z" fill="#ead9bb"></path><path d="M-28-18L0-40l28 22-4 5H-24z" fill="{c}"></path><path d="M-6 0v-12h10V0z" fill="#5b3a22"></path></g>'
mapsvg=f'''<svg width="680" height="632" viewBox="0 0 680 632" aria-hidden="true" style="position: absolute; left: 0; top: 0">
<path d="M0 0h680v632H0z" fill="#3cb9c6"></path>
<path d="M96 330c-20-110 50-226 190-240 120-40 270 0 306 120 40 100 20 250-90 320-110 60-250 50-320-20-54-40-76-110-86-180z" fill="#7bdcdc"></path>
<path d="M122 334c-20-100 46-202 172-216 112-36 244 2 274 108 34 90 16 224-80 284-100 52-226 44-288-18-48-36-68-96-78-158z" fill="#f6d991"></path>
<path d="M148 330c-16-86 44-172 154-186 98-30 212 4 238 96 28 80 12 190-70 242-88 44-196 36-250-18-40-32-62-82-72-134z" fill="#7cc36a"></path>
<path d="M300 144c98-30 214 4 240 96 28 80 12 190-70 242-20 10-42 17-64 20 60-60 88-130 70-200-20-80-90-130-176-158z" fill="#62ad57"></path>
<path d="M392 246l62-104c10-14 24-14 34 0l66 106c-40 24-120 24-162-2z" fill="#8d8f8a"></path>
<path d="M472 132c6 0 12 4 16 10l66 106c-22 14-54 20-86 19 14-46 14-92 4-135z" fill="#6d706d"></path>
<path d="M454 142c10-14 24-14 34 0l14 23-14-5-12 9-14-10-18 6z" fill="#ffffff"></path>
<path d="M412 262c-30 30-90 24-110 60s20 60 0 100c-14 30-60 40-84 66l18 10c30-24 78-34 92-72 12-36-14-60 2-88 18-30 84-20 108-60z" fill="#3cb9c6"></path>
<path d="M300 280h76v44h-76z" fill="#8b5a33"></path><path d="M304 285h68v6h-68zm0 11h68v6h-68zm0 11h68v6h-68z" fill="#5da24c"></path>
<path d="M166 408c0-12 90-12 90 0v32c0 12-90 12-90 0z" fill="#9ad47f"></path><path d="M166 408h4v28h-4zm18-5h4v28h-4zm20-3h4v28h-4zm20 1h4v28h-4zm26 6h4v28h-4zM166 414h90v4h-90z" fill="#ffffff"></path>
{hut(446,464,"#e0563b")}{hut(506,470,"#2f78bd",.9)}{hut(382,536,"#d99a1c",.9)}
<path d="M196 262l8-46h22l8 46z" fill="#fff8ea"></path><path d="M215 216h11l8 46h-15z" fill="#ead9bb"></path><path d="M190 218l25-22 25 22z" fill="#a02c6d"></path>
{tree(270,216)}{tree(296,232,.8)}{tree(250,300,.9)}{tree(520,330)}{tree(546,350,.8)}{tree(424,380,.9)}{tree(270,470,.8)}{tree(330,200,.7)}
{palm(150,300,1)}{palm(196,500,1.1)}{palm(320,560,.9)}{palm(560,430,1)}{palm(500,530,.9)}
<path d="M40 560c20-8 40 8 60 0m-30 26c20-8 40 8 60 0M590 70c20-8 40 8 60 0m-80 20c20-8 40 8 60 0M36 120c20-8 40 8 60 0" stroke="#ffffff" stroke-width="4" stroke-linecap="round" fill="none" opacity=".7"></path>
<path d="M560 566h64l-12 22h-40z" fill="#8a4b2a"></path><path d="M592 562v-54c18 14 28 30 30 50zm-4 0v-44c-14 12-20 26-22 40z" fill="#ffffff"></path>
</svg>'''
ib=lambda lab,ic:f'<button aria-label="{lab}" style="width: 44px; height: 44px; border: 0; background: transparent; color: #ffffff; display: flex; align-items: center; justify-content: center">{svg(ic,20)}</button>'
body=f'''<div style="height: 48px; padding: 0 8px 0 16px; display: flex; align-items: center; gap: 10px; background: #0b5560; color: #ffffff">
{svg("sprout",22,"#ffd447")}<span style="font-size: 18px; font-weight: 600; flex-grow: 1">Island Steward</span>{ib("Settings","gear")}{ib("Close","close")}</div>
<div style="position: relative; width: 1000px; height: 632px; background: #3cb9c6; color: #12323a">
{mapsvg}
<div style="position: absolute; left: 16px; top: 16px; background: #ffffff; border-radius: 16px; padding: 10px 16px 12px; width: 236px; box-sizing: border-box">
<div style="display: flex; justify-content: space-between; align-items: baseline"><span style="font-size: 20px; line-height: 26px; font-weight: 600">Rank 13</span><span style="font-size: 14px">24% to rank 14</span></div>
<div style="height: 10px; border-radius: 5px; background: #cfe9ec; margin-top: 6px"><div style="width: 24%; height: 10px; border-radius: 5px; background: #0e8794"></div></div></div>
<sc-for list="{{{{ pins }}}}" as="p" hint-placeholder-count="6">
<button onClick="{{{{ p.pick }}}}" aria-pressed="{{{{ p.on }}}}" style="position: absolute; left: {{{{ p.x }}}}; top: {{{{ p.y }}}}; transform: translate(-50%, -100%); border: 0; background: transparent; padding: 0; display: flex; flex-direction: column; align-items: center; gap: 3px; z-index: {{{{ p.z }}}}">
<span style="position: relative; width: {{{{ p.size }}}}; height: {{{{ p.size }}}}; border-radius: 50%; background: {{{{ p.bg }}}}; border: 4px solid {{{{ p.ring }}}}; box-sizing: border-box; display: flex; align-items: center; justify-content: center"><svg width="28" height="28" viewBox="0 0 24 24" aria-hidden="true"><path fill="#ffffff" fill-rule="evenodd" d="{{{{ p.d }}}}"></path></svg>
<sc-if value="{{{{ p.badge }}}}" hint-placeholder-val="{{{{ true }}}}"><span style="position: absolute; right: -12px; top: -10px; min-width: 26px; height: 26px; padding: 0 6px; box-sizing: border-box; border-radius: 13px; background: #d42a1e; color: #ffffff; font-size: 15px; line-height: 26px; font-weight: 600">{{{{ p.badge }}}}</span></sc-if></span>
<span style="background: #ffffff; color: #12323a; border-radius: 10px; padding: 1px 10px; font-size: 15px; line-height: 21px; font-weight: 500">{{{{ p.name }}}}</span></button>
</sc-for>
<div style="position: absolute; right: 16px; top: 16px; bottom: 16px; width: 316px; box-sizing: border-box; background: #ffffff; border-radius: 22px; padding: 20px; display: flex; flex-direction: column; gap: 14px">
<div style="display: flex; align-items: center; gap: 12px"><span style="width: 52px; height: 52px; border-radius: 26px; background: {{{{ now.bg }}}}; display: flex; align-items: center; justify-content: center; flex: none"><svg width="30" height="30" viewBox="0 0 24 24" aria-hidden="true"><path fill="#ffffff" fill-rule="evenodd" d="{{{{ now.d }}}}"></path></svg></span><h1 style="margin: 0; font-size: 28px; line-height: 32px; font-weight: 600">{{{{ now.name }}}}</h1></div>
<p style="margin: 0; font-size: 17px; line-height: 24px">{{{{ now.text }}}}</p>
<div style="display: flex; flex-direction: column; gap: 8px">
<sc-for list="{{{{ now.jobs }}}}" as="j" hint-placeholder-count="2"><div style="background: #e4f5f6; border-radius: 12px; padding: 10px 12px; font-size: 16px; line-height: 21px; display: flex; gap: 10px; align-items: center"><span style="color: #0e8794">{svg("next",16)}</span><span>{{{{ j }}}}</span></div></sc-for></div>
<button style="border: 0; border-radius: 16px; height: 56px; background: #ffd447; color: #3a2a00; font-size: 19px; font-weight: 600">{{{{ now.go }}}}</button>
<div style="font-size: 15px; line-height: 20px; text-align: center">{{{{ now.note }}}}</div>
<div style="flex-grow: 1"></div>
<div style="border-top: 2px solid #e4f5f6; padding-top: 14px; display: flex; flex-direction: column; gap: 8px">
<div style="font-size: 15px; line-height: 20px">Or let me do the whole island:</div>
<button style="border: 0; border-radius: 16px; height: 60px; background: #0b6d78; color: #ffffff; font-size: 20px; font-weight: 600; display: flex; align-items: center; justify-content: center; gap: 10px">{svg("play",20)}<span>Do everything</span></button></div>
</div></div>'''
script="places = "+json.dumps(data)+''';
state = { pick: 0 };
renderVals() {
  const n = this.state.pick;
  return { now: this.places[n], pins: this.places.map((p, i) => ({ ...p, on: i === n, size: i === n ? '64px' : '52px', ring: i === n ? '#ffd447' : '#ffffff', z: i === n ? 3 : 2, pick: () => this.setState({ pick: i }) })) };
}'''
page("Map","Island map","Fredoka:wght@400;500;600",F,1000,680,body,script)
