import json,sys
A=[("Main",0,0,460,860,"1. One big button",1),("Map",540,0,1000,680,"2. Island map",1),("Quest",1620,0,560,900,"3. Quest trail",0),
("Planner",0,1020,1040,830,"4. Dashboard",0),("Overlay",1120,1020,1060,600,"5. Little helper on screen",0),
("IconPlugin",0,1970,1060,600,"Plugin icon ideas",0),("IconActions",1140,1970,1040,600,"Button icons",0)]
have=sys.argv[1:]; p="canvas/project/canvas.json"; d=json.load(open(p)); d["boards"]={}
for n,x,y,w,h,t,i in A:
    if n in have:
        d["boards"][n+".dc.html"]=dict(x=x,y=y,w=w,h=h,title=t,**({"is_interactive":True} if i else {}))
d["order"]=list(d["boards"]); json.dump(d,open(p,"w"),indent=1)
