"""run.py <out.png> scene=key w=512 spp=100 ... : renders one scene in headless Chrome on the graphics card."""
import sys,os,re,subprocess,base64,html
here=os.path.dirname(os.path.abspath(__file__));CH=r"C:\Program Files\Google\Chrome\Application\chrome.exe"
def go(out,**q):
    q["s"]=q.pop("scene");u="file:///"+here.replace("\\","/").replace(" ","%20")+"/ink.html?"+"&".join(f"{a}={b}" for a,b in q.items())
    r=subprocess.run([CH,"--headless=new","--use-angle=d3d11","--ignore-gpu-blocklist","--allow-file-access-from-files",f"--user-data-dir={here}/prof_{os.path.basename(out)}","--dump-dom",u],capture_output=True,timeout=110).stdout.decode("utf-8","ignore")
    l=re.search(r'data-log="([^"]*)"',r);m=re.search(r'data-png="data:image/png;base64,([^"]+)"',r);print(out,html.unescape(l[1])[:1500] if l else r[:300])
    if m: open(out,"wb").write(base64.b64decode(m[1]))
if __name__=="__main__": go(sys.argv[1],**dict(a.split("=") for a in sys.argv[2:]))
