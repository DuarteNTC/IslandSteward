"""build.py preview : draws every board with local pictures. build.py publish <assets.json> : writes the canvas files."""
import sys,os,json,re,subprocess,shutil
from concurrent.futures import ThreadPoolExecutor
import desk,boards
from lib import page
ALL=desk.ALL+[boards.P];here=os.path.dirname(os.path.abspath(__file__));up=os.path.join(here,"..","up")
CH=r"C:\Program Files\Google\Chrome\Application\chrome.exe"
def fill(s,m): return re.sub(r"@@([\w-]+)@@",lambda x:m(x[1]),s)
if sys.argv[1]=="preview":
    only=sys.argv[2:];os.makedirs("pv",exist_ok=True)
    def one(p):
        f,ti,fo,w,h,b,d=p
        u=lambda n:"file:///"+os.path.abspath(os.path.join(up,n+(".jpg" if os.path.exists(os.path.join(up,n+".jpg")) else ".png"))).replace("\\","/").replace(" ","%20")
        html=f'<!doctype html><meta charset=utf-8><link rel=stylesheet href="https://fonts.googleapis.com/css2?{fo}&display=swap"><style>body{{margin:0;background:#888}}</style>'+fill(b,u).replace("{{lead}}",u(d))
        html+="<script>document.fonts.ready.then(()=>{let o=[];document.querySelectorAll('body *').forEach(e=>{const s=getComputedStyle(e);if(e.scrollWidth>e.clientWidth+1&&e.clientWidth&&s.display!='inline')o.push('W '+e.tagName+' '+e.scrollWidth+'>'+e.clientWidth+' '+e.textContent.slice(0,40));if(e.scrollHeight>e.clientHeight+2&&e.clientHeight&&s.display!='inline')o.push('H '+e.tagName+' '+e.scrollHeight+'>'+e.clientHeight+' '+e.textContent.slice(0,40))});document.title=JSON.stringify(o)})</script>"
        q=os.path.join(here,"pv",f+".html");open(q,"w",encoding="utf-8").write(html);url="file:///"+q.replace("\\","/").replace(" ","%20");c=[CH,"--headless=new","--disable-gpu","--hide-scrollbars",f"--user-data-dir={here}/pv/prof{f}",f"--window-size={w},{h}","--virtual-time-budget=6000"]
        subprocess.run(c+[f"--screenshot={here}/pv/{f}.png",url],timeout=50,stdout=subprocess.DEVNULL,stderr=subprocess.DEVNULL)
        r=subprocess.run(c+["--dump-dom",url],timeout=50,capture_output=True).stdout.decode("utf-8","ignore");m=re.search(r"<title>(.*?)</title>",r,re.S);return f,(m[1] if m else "no title")
    with ThreadPoolExecutor(6) as ex:
        for f,o in ex.map(one,[p for p in ALL if not only or p[0] in only]): print(f,o[:900])
else:
    a=json.load(open(sys.argv[2],encoding="utf-8"));out=os.path.join(here,"canvas","project");os.makedirs(out,exist_ok=True)
    for f,ti,fo,w,h,b,d in ALL: open(os.path.join(out,f+".dc.html"),"w",encoding="utf-8",newline="\n").write(fill(page(f,ti,fo,w,h,b,d),lambda n:a[n]))
