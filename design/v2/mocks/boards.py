"""The board that shows the final logo, what was cut out of it and the interface icons."""
H="'Alegreya', Georgia, serif";F="'Alegreya Sans', 'Segoe UI', sans-serif";INK="#211008"
def img(n,w,h=None,x="",a=""): return f'<img src="@@{n}@@" alt="{a}" style="width: {w}px; height: {h or w}px; flex: none; display: block; {x}">'
def t(s,z,c="#fff6ee",wt=500,x="",tag="div",lh=1.25): return f'<{tag} style="margin: 0; font-size: {z}px; font-weight: {wt}; color: {c}; line-height: {lh}; {x}">{s}</{tag}>'
def at(x,y,s,w=None): return f'<div style="position: absolute; left: {x}px; top: {y}px; {f"width: {w}px" if w else ""}">{s}</div>'
h2=lambda s:t(s,28,"#ffd98a",800,f"font-family: {H}","h2",1.1);M="#d2c0e6"
N=[("today","Today"),("workshop","Workshops"),("list","Shopping list"),("island","My island"),("pasture","Pasture"),("farm","Farm EXP"),("goals","Goals"),("quests","Quests"),("history","History"),("settings","Settings"),("crops","Crops"),("granary","Granaries"),("cowries","Cowries")]
b=at(48,44,h2("A logo final")+t("Fundo branco removido: funciona sobre claro e escuro.",18,M,500,"margin-top: 4px"),620)
b+=at(48,130,img("icon",380,a="Logo final"))+at(470,140,img("icon",128))+at(470,290,img("iconsmall",72))+at(560,302,img("iconsmall",48))+at(626,310,img("iconsmall",32))+at(470,374,t("128, 72, 48 e 32 px",16,M))
b+=at(470,412,img("face",80,61))+at(562,420,t("Em tamanho pequeno, só o rosto.",16,M,500,"",lh=1.2),130)
b+=at(760,44,h2("O guaxinim recortado")+t("Fica nivelado para apoiar as patas na borda do painel.",18,M,500,"margin-top: 4px"),800)
b+=at(760,132,img("deskhead",370,317,a="Cabeça e cauda"))+at(1170,152,img("deskpaws",370,317,a="Patas"))
b+=at(48,560,h2("Ícones da interface"))
b+="".join(at(48+i*119,620,f'<div style="width: 112px; display: flex; flex-direction: column; align-items: center; gap: 8px">{img(n,84)}{t(l,16,"#fff6ee",500,"white-space: nowrap")}{img(n,32)}</div>') for i,(n,l) in enumerate(N))
P=("Icons","Logo e peças","family=Alegreya:wght@700;800&family=Alegreya+Sans:wght@500;700;800",1640,810,f'<div style="position: relative; width: 1640px; height: 810px; box-sizing: border-box; background: linear-gradient(180deg, #1c0f32 0%, #39225c 100%); font-family: {F}; font-variant-numeric: lining-nums; overflow: hidden; border-radius: 10px">{b}</div>',"")
