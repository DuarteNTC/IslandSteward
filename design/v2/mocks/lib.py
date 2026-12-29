import json
NAMES=["crate","ledger","bell"]
LEAD="{{lead}}";HERO="{{hero}}"
def t(s,size,color,weight=400,x="",tag="div",lh=1.4): return f'<{tag} style="margin: 0; font-size: {size}px; font-weight: {weight}; color: {color}; line-height: {lh}; {x}">{s}</{tag}>'
def row(*k,gap=12,x="align-items: center"): return f'<div style="display: flex; gap: {gap}px; {x}">{"".join(k)}</div>'
def col(*k,gap=4,x=""): return f'<div style="display: flex; flex-direction: column; gap: {gap}px; {x}">{"".join(k)}</div>'
def img(n,s,alt="",x="",h=None): return f'<img src="{n if n.startswith("{{") else "@@"+n+"@@"}" alt="{alt}" style="width: {s}px; height: {h or s}px; flex: none; display: block; {x}">'
def btn(s,bg,ink,size=15,x="",weight=600): return f'<button type="button" style="font: inherit; font-size: {size}px; font-weight: {weight}; line-height: 1.2; color: {ink}; background: {bg}; border: 0; border-radius: 4px; padding: 11px 18px; cursor: pointer; white-space: nowrap; {x}">{s}</button>'
def bar(p,w,h,bg,fg,x=""): return f'<div style="width: {w}; height: {h}px; background: {bg}; flex: none; {x}"><div style="width: {p}%; height: 100%; background: {fg}"></div></div>'
def at(x,y,s,w=None,h=None,e=""): return f'<div style="position: absolute; left: {x}px; top: {y}px; {f"width: {w}px; " if w else ""}{f"height: {h}px; " if h else ""}{e}">{s}</div>'
SVG=lambda d,s,c,w=1.6,vb=16: f'<svg width="{s}" height="{s}" viewBox="0 0 {vb} {vb}" fill="none" stroke="{c}" stroke-width="{w}" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true" style="flex: none; display: block">{d}</svg>'
TICK='<path d="M3 8.5l3.2 3.2L13 4.8"/>';NEXT='<path d="M6 3.5L10.5 8 6 12.5"/>';CLOSE='<path d="M4 4l8 8M12 4l-8 8"/>';DOWN='<path d="M3.5 6L8 10.5 12.5 6"/>';STOP='<path d="M4 4h8v8H4z" fill="currentColor"/>';WARN='<path d="M8 2.5l6 11H2z"/><path d="M8 7v3M8 11.8v.1"/>'
def frame(w,h,body,bg,ink,font,bar_,mut,line,x=""):
    return f'''<div style="width: {w}px; height: {h}px; box-sizing: border-box; background: {bg}; color: {ink}; font-family: {font}; border: 1px solid {line}; border-radius: 6px; overflow: hidden; display: flex; flex-direction: column; {x}"><div style="height: 28px; flex: none; box-sizing: border-box; padding: 0 12px; background: {bar_}; display: flex; align-items: center; gap: 9px">{SVG(DOWN,12,mut)}{t("Island Steward",13,mut,500)}<div style="flex: 1"></div>{SVG(CLOSE,12,mut)}</div>{body}</div>'''
def page(file,title,fonts,w,h,body,default,css=""):
    used="{{lead}}" in body or "{{hero}}" in body
    p={"$preview":{"width":w,"height":h}}
    if used: p={"icon":{"editor":"enum","options":NAMES,"default":default,"section":"Plugin icon"},**p}
    v="return {};"
    if used:
        a="{"+",".join(f"'{n}':'@@{n}@@'" for n in NAMES)+"}"
        v=f"const tiles = {a};\nconst k = tiles[this.props.icon] ? this.props.icon : '{default}';\nreturn {{ lead: tiles[k] }};"
    return f'''<!doctype html>
<html lang="{"pt-BR" if file=="Icons" else "en"}">
<head>
<meta charset="utf-8">
<title>{title}</title>
<script src="./support.js"></script>
</head>
<body>
<x-dc>
<helmet>
<link rel="stylesheet" href="https://fonts.googleapis.com/css2?{fonts}&display=swap">
<style>
body{{margin:0}}
a{{color:inherit}}a:hover{{color:inherit}}
{css}</style>
</helmet>
{body}
</x-dc>
<script type="text/x-dc" data-dc-script data-props='{json.dumps(p)}'>
class Component extends DCLogic {{
renderVals() {{
{v}
}}
}}
</script>
</body>
</html>
'''
