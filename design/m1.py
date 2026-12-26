from lib import *
F="'Baloo 2', 'Trebuchet MS', sans-serif"
rows=[("bowl","#f26b4e","Feed 3 hungry animals","You have 4 Sweetfeed"),("paw","#c9702f","Collect from 4 animals","Fleece, fur and fangs"),
("sprout","#3f9b4f","Plant 19 empty plots","Your seeds are ready"),("hammer","#7a5ec9","Upgrade Workshop 3","You have all the materials"),
("granary","#c08a14","Send both granaries","Costs about 500 cowries"),("calendar","#2478c4","Plan next week's crafts","Picks what sells best")]
js="const R="+json.dumps([dict(d=I[a],bg=b,name=c,sub=d) for a,b,c,d in rows])+";"
body=f'''<div style="height: 100%; display: flex; flex-direction: column; background: #0d4650; color: #ffffff">
<div style="height: 48px; padding: 0 8px 0 16px; display: flex; align-items: center; gap: 10px; background: #08343c; flex: none">
{svg("sprout",22,"#ffd447")}
<span style="font-size: 18px; font-weight: 700; flex-grow: 1">Island Steward</span>
<button aria-label="Settings" style="width: 44px; height: 44px; border: 0; background: transparent; color: #bfe3e4; display: flex; align-items: center; justify-content: center">{svg("gear",20)}</button>
<button aria-label="Close" style="width: 44px; height: 44px; border: 0; background: transparent; color: #bfe3e4; display: flex; align-items: center; justify-content: center">{svg("close",18)}</button>
</div>
<div style="height: 138px; position: relative; overflow: hidden; background: #8fdce0; flex: none">
<svg width="460" height="138" viewBox="0 0 460 138" aria-hidden="true" style="position: absolute; inset: 0">
<circle cx="372" cy="42" r="24" fill="#ffd447"></circle>
<path d="M30 40c4-12 20-14 26-4 10-4 20 4 18 12H26c-4-2-2-8 4-8z" fill="#ffffff" opacity=".85"></path>
<path d="M0 92h460v46H0z" fill="#2aa3ad"></path>
<path d="M210 96c22-44 60-62 92-46 26-10 58 14 74 46z" fill="#4f9d58"></path>
<path d="M302 50c26-10 58 14 74 46h-46c-4-20-12-36-28-46z" fill="#37803f"></path>
<path d="M176 100c40-14 200-14 248 0 14 12-250 14-248 0z" fill="#f4d58d"></path>
<path d="M238 92c2-16 0-26-4-36l5-1c5 11 7 22 5 37z" fill="#8a5a34"></path>
<path d="M237 56c-14-8-24-4-30 6 10-4 20-4 30-6zm0 0c-6-14-18-16-28-10 12 0 20 4 28 10zm0 0c8-13 20-14 28-6-12-1-20 2-28 6zm0 0c14-4 24 2 27 13-8-7-17-11-27-13z" fill="#2d8a44"></path>
<path d="M290 92V74l16-11 16 11v18z" fill="#ffffff"></path><path d="M284 76l22-17 22 17-4 5-18-13-18 13z" fill="#f26b4e"></path><path d="M301 92V80h10v12z" fill="#0d4650"></path>
<path d="M0 112c60-8 100 6 160 0s100-6 160 0 90 4 140-2v28H0z" fill="#1c8791"></path>
</svg>
<div style="position: absolute; left: 20px; bottom: 14px; color: #ffffff">
<div style="font-size: 30px; line-height: 32px; font-weight: 800; color: #08343c; margin-bottom: 18px">Rank 13</div>
</div>
</div>
<div style="padding: 14px 20px 0; flex: none">
<div style="display: flex; justify-content: space-between; font-size: 15px; line-height: 20px"><span>11,097 of 45,500 EXP</span><span style="display: flex; gap: 6px; align-items: center">{svg("shell",16,"#ffd447")} 1,045 cowries</span></div>
<div style="height: 12px; border-radius: 6px; background: #08343c; margin-top: 6px"><div style="width: 24%; height: 12px; border-radius: 6px; background: #ffd447"></div></div>
</div>
<div style="padding: 16px 20px 12px; flex: none">
<sc-if value="{{{{ idle }}}}" hint-placeholder-val="{{{{ true }}}}"><button onClick="{{{{ start }}}}" style="width: 100%; height: 72px; border: 0; border-radius: 18px; background: #ff7a59; box-shadow: 0 5px 0 #c94d2f; color: #2b0d05; display: flex; align-items: center; justify-content: center; gap: 12px; font-size: 24px; font-weight: 800">{svg("play",24)}<span>{{{{ label }}}}</span></button></sc-if>
<sc-if value="{{{{ busy }}}}" hint-placeholder-val="{{{{ false }}}}"><button onClick="{{{{ stop }}}}" style="width: 100%; height: 72px; border: 0; border-radius: 18px; background: #ffffff; box-shadow: 0 5px 0 #a9c9cb; color: #a3230d; display: flex; align-items: center; justify-content: center; gap: 12px; font-size: 24px; font-weight: 800">{svg("stop",22)}<span>Stop</span></button></sc-if>
<div style="text-align: center; font-size: 15px; line-height: 20px; color: #bfe3e4; margin-top: 13px">{{{{ hint }}}}</div>
</div>
<div style="padding: 0 12px; display: flex; flex-direction: column; gap: 6px; flex-grow: 1">
<sc-for list="{{{{ rows }}}}" as="r" hint-placeholder-count="6">
<button onClick="{{{{ r.flip }}}}" aria-pressed="{{{{ r.on }}}}" style="border: 0; text-align: left; color: #ffffff; background: {{{{ r.back }}}}; border-radius: 14px; padding: 8px 12px; min-height: 56px; display: flex; align-items: center; gap: 12px; opacity: {{{{ r.fade }}}}">
<span style="width: 40px; height: 40px; border-radius: 11px; background: {{{{ r.bg }}}}; display: flex; align-items: center; justify-content: center; flex: none"><svg width="24" height="24" viewBox="0 0 24 24" aria-hidden="true"><path fill="#ffffff" fill-rule="evenodd" d="{{{{ r.d }}}}"></path></svg></span>
<span style="flex-grow: 1; min-width: 0"><span style="display: block; font-size: 17px; line-height: 21px; font-weight: 700">{{{{ r.name }}}}</span><span style="display: block; font-size: 14px; line-height: 18px; color: #bfe3e4">{{{{ r.note }}}}</span></span>
<span style="width: 28px; height: 28px; border-radius: 14px; border: 2px solid {{{{ r.edge }}}}; background: {{{{ r.dot }}}}; box-sizing: border-box; display: flex; align-items: center; justify-content: center; flex: none"><svg width="18" height="18" viewBox="0 0 24 24" aria-hidden="true"><path fill="{{{{ r.tick }}}}" d="{I["check"]}"></path></svg></span>
</button>
</sc-for>
</div>
<div style="margin: 12px; padding: 12px 14px; border-radius: 14px; background: #08343c; display: flex; align-items: center; gap: 12px; flex: none">{svg("clock",24,"#ffd447")}<span style="font-size: 15px; line-height: 20px">Boiling Bathhouse will be finished in about 4 hours. Come back then to complete it.</span></div>
</div>'''
script=js.replace("const R=","rows = ").rstrip(";")+''';
state = { off: {}, run: false, step: 0, done: false };
componentWillUnmount() { clearInterval(this.timer); }
picked() { return this.rows.map((r, i) => i).filter((i) => !this.state.off[i]); }
renderVals() {
  const s = this.state, list = this.picked(), n = list.length;
  const now = s.run ? list[s.step] : -1;
  const isDone = (i) => (s.run && list.indexOf(i) >= 0 && list.indexOf(i) < s.step) || (s.done && !s.off[i]);
  return {
    idle: !s.run, busy: s.run,
    label: s.done ? 'All done, run again' : 'Do my chores',
    hint: s.run ? 'Step ' + (s.step + 1) + ' of ' + n + ': ' + this.rows[now].name : s.done ? 'Nice! Your island is taken care of.' : n + ' things to do. Tap one to skip it.',
    start: () => { if (!n) return; clearInterval(this.timer); this.setState({ run: true, step: 0, done: false });
      this.timer = setInterval(() => this.setState((p) => { if (p.step + 1 >= n) { clearInterval(this.timer); return { run: false, done: true }; } return { step: p.step + 1 }; }), 1500); },
    stop: () => { clearInterval(this.timer); this.setState({ run: false }); },
    rows: this.rows.map((r, i) => { const on = !s.off[i], ok = isDone(i); return { ...r, on,
      note: !on ? 'Skipped' : ok ? 'Done' : i === now ? 'Working on it now' : r.sub,
      back: i === now ? '#1c7c86' : '#135863', fade: on ? 1 : 0.6,
      edge: ok ? '#ffd447' : on ? '#ffffff' : '#7fb3b7', dot: ok ? '#ffd447' : 'transparent', tick: ok ? '#08343c' : on ? '#ffffff' : 'transparent',
      flip: () => { if (!s.run) this.setState((p) => ({ done: false, off: { ...p.off, [i]: !p.off[i] } })); } }; }),
  };
}'''
page("Main","One big button","Baloo+2:wght@500;700;800",F,460,860,body,script)
