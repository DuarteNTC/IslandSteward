// 2D outlines, drawn on a canvas (-1..1, y up) and turned into signed distance textures.
function blade(c,x,y,a,L,drop,w,teeth){ // one palm frond: a drooping spine with a smooth back and a cut lower edge
  const n=44,up=[],lo=[];const dx=Math.cos(a),dy=Math.sin(a);
  const P=t=>[x+dx*L*t,y+dy*L*t-drop*L*t*t];
  for(let i=0;i<=n;i++){const t=i/n,[px,py]=P(t),[qx,qy]=P(Math.min(1.001,t+.01)),[rx,ry]=P(t-.01);let nx=-(qy-ry),ny=qx-rx;const m=Math.hypot(nx,ny);nx/=m;ny/=m;if(ny<0){nx=-nx;ny=-ny}
    const env=Math.pow(Math.sin(Math.PI*Math.min(1,.06+.94*Math.pow(t,.72))),.8)*w;up.push([px+nx*env*.45,py+ny*env*.45]);
    const saw=teeth?(1-.62*((t*teeth)%1)*(t>.12?1:0)):1;const bx=(qx-rx)/m,by=(qy-ry)/m;lo.push([px-nx*env*saw+bx*env*.25,py-ny*env*saw+by*env*.25])}
  c.beginPath();up.concat(lo.reverse()).forEach((p,i)=>i?c.lineTo(p[0],p[1]):c.moveTo(p[0],p[1]));c.closePath();c.fill()}
function trunk(c,x0,y0,x1,y1,b,w0,w1){const n=40,A=[],B=[];for(let i=0;i<=n;i++){const t=i/n,u=1-t,cx=(x0+x1)/2+b,cy=(y0+y1)/2;const x=u*u*x0+2*u*t*cx+t*t*x1,y=u*u*y0+2*u*t*cy+t*t*y1;const dx=2*u*(cx-x0)+2*t*(x1-cx),dy=2*u*(cy-y0)+2*t*(y1-cy),m=Math.hypot(dx,dy),w=w0+(w1-w0)*Math.pow(t,.7)+(t<.12?(.12-t)*w0*3:0);A.push([x-dy/m*w,y+dx/m*w]);B.push([x+dy/m*w,y-dx/m*w])}
  c.beginPath();A.concat(B.reverse()).forEach((p,i)=>i?c.lineTo(p[0],p[1]):c.moveTo(p[0],p[1]));c.closePath();c.fill()}
function palm(c,x,y,s,lean,teeth=7,fat=1){ // foot at x,y ; s = height
  const tx=x+lean*s,ty=y+s*.70;trunk(c,x,y,tx,ty,-lean*s*.55,s*.040*fat,s*.024*fat);
  const F=[[1.42,.40,.30,.085],[.92,.47,.62,.10],[.42,.50,.72,.105],[-.12,.42,.78,.10],[2.02,.45,.52,.095],[2.62,.50,.70,.105],[3.22,.43,.80,.10]];
  for(const[a,L,d,w]of F)blade(c,tx,ty,a,L*s,d,w*s*fat,teeth);c.beginPath();c.arc(tx,ty,s*.045*fat,0,7);c.fill()}
const rr=(c,x,y,w,h,r)=>{c.beginPath();c.roundRect(x,y,w,h,r);c.fill()};
function edt(m,N){const f=new Float32Array(N*N);for(let k=0;k<N*N;k++)f[k]=m[k]?0:1e12;const v=new Int32Array(N),z=new Float64Array(N+1),g=new Float64Array(N);
  const go=(o,st)=>{for(let q=0;q<N;q++)g[q]=f[o+q*st];let k=0;v[0]=0;z[0]=-1e20;z[1]=1e20;for(let q=1;q<N;q++){let s;do{s=((g[q]+q*q)-(g[v[k]]+v[k]*v[k]))/(2*q-2*v[k])}while(s<=z[k]&&--k>=0);k++;v[k]=q;z[k]=s;z[k+1]=1e20}k=0;for(let q=0;q<N;q++){while(z[k+1]<q)k++;f[o+q*st]=(q-v[k])**2+g[v[k]]}};
  for(let i=0;i<N;i++)go(i,N);for(let j=0;j<N;j++)go(j*N,1);for(let k=0;k<N*N;k++)f[k]=Math.sqrt(f[k]);return f}
function sdfFromMask(m,N,n){const a=edt(m,N),inv=new Uint8Array(N*N);for(let k=0;k<N*N;k++)inv[k]=m[k]?0:1;const b=edt(inv,N),r=N/n,o=new Float32Array(n*n);
  for(let j=0;j<n;j++)for(let i=0;i<n;i++){let s=0;for(let y=0;y<r;y++)for(let x=0;x<r;x++){const k=(j*r+y)*N+i*r+x;s+=a[k]-b[k]+(m[k]?.5:-.5)}o[j*n+i]=s/(r*r)*2/N}return o}
function sdfDraw(fn,N=2048,n=1024){const cv=new OffscreenCanvas(N,N),c=cv.getContext('2d',{willReadFrequently:true});c.setTransform(N/2,0,0,N/2,N/2,N/2);c.fillStyle='#fff';c.strokeStyle='#fff';fn(c);const d=c.getImageData(0,0,N,N).data,m=new Uint8Array(N*N);for(let k=0;k<N*N;k++)m[k]=d[k*4+3]>127?1:0;return sdfFromMask(m,N,n)}
function sdfRelief(R,lev,view,N=1024,n=1024){ // view = centre x, centre z, half width (yalms); row 0 = south, so y goes up to the north
  const m=new Uint8Array(N*N),V=R.v;for(let j=0;j<N;j++)for(let i=0;i<N;i++){const x=view[0]+((i+.5)/N*2-1)*view[2],z=view[1]-((j+.5)/N*2-1)*view[2];let a=Math.max(0,Math.min(R.w-1.001,(x-R.x0)/R.s)),b=Math.max(0,Math.min(R.h-1.001,(z-R.z0)/R.s));const p=a|0,q=b|0,f=a-p,g=b-q,k=q*R.w+p;const h=(V[k]*(1-f)+V[k+1]*f)*(1-g)+(V[k+R.w]*(1-f)+V[k+R.w+1]*f)*g;m[j*N+i]=h>lev?1:0}return sdfFromMask(m,N,n)}
function soften(a,r,n=1024){let b=a;for(let q=0;q<3;q++){const c=new Float32Array(n*n),d=new Float32Array(n*n);for(let j=0;j<n;j++)for(let i=0;i<n;i++){let s=0;for(let k=-r;k<=r;k++)s+=b[j*n+Math.max(0,Math.min(n-1,i+k))];c[j*n+i]=s/(2*r+1)}for(let j=0;j<n;j++)for(let i=0;i<n;i++){let s=0;for(let k=-r;k<=r;k++)s+=c[Math.max(0,Math.min(n-1,j+k))*n+i];d[j*n+i]=s/(2*r+1)}b=d}return b}
