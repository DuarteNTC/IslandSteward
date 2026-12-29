// deep shadow, shadow, middle, light, highlight. The brown, gold and paper come from the Tailor's Errands icon.
const MAT={leather:['#17244f','#26407f','#3f66b4','#6b96dd','#b9d4ff'],wood:['#4a2411','#7d4722','#b87840','#dba063','#ffdca6'],woodd:['#32170a','#5d3216','#905a2c','#b98148','#eec084'],dark:['#160a05','#2a150b','#43240f','#5f3818','#8d5c30'],
gold:['#6d3510','#b06a20','#e6a540','#fbd072','#fff6c8'],paper:['#b08662','#dcb892','#f6dfc0','#fff3e2','#ffffff'],teal:['#0a3a66','#1263a4','#1f8ddc','#58bdf6','#d6f5ff'],leaf:['#1e4215','#3a6d20','#6c9d2c','#a8c83c','#ecf28a'],leafd:['#17361a','#2b5722','#4c7f2c','#7da738','#c4dc6a'],
steel:['#2b3346','#54627e','#8fa0bd','#c6d2e6','#ffffff'],thatch:['#6d3f12','#a86c22','#dca444','#f6cf74','#fff2b8'],orange:['#7a2408','#bd4c10','#f07f22','#ffac48','#ffe6a4'],red:['#6d0f1c','#a81a2c','#de3036','#fa5f4e','#ffb89c'],sand:['#94683a','#cc9c5c','#f0cc86','#fde6ac','#fff8dc'],stone:['#4c3830','#7a5c4c','#a98468','#cfa884','#f2dcc0'],water:['#0d3f78','#1766b4','#2790e4','#66c4f8','#def8ff'],glass:['#2c5a80','#5a93bc','#9ccbe8','#d4eefb','#ffffff'],rope:['#5f3a18','#9b6c34','#cfa058','#eecb88','#fff2cc'],purple:['#2c1744','#4a2a66','#6f4490','#9a70ba','#dcbcee'],cream:['#c08e88','#e2bdb0','#f8e2d6','#fff1e8','#ffffff']};
const SHINY=new Set(['gold','steel','glass','teal','water']);
const DECO={1:[[.29,.21,.17],0],2:[[.93,.70,.42],0],3:[[.35,.26,.20],1],4:[[.45,.86,.78],0],5:[[.62,.56,.52],1]};
const LIB=`
float chis(float d,float z,float h){return max(d*.75,(abs(z)-clamp(-d,0.,h))*.62);}
float stitch(float d,float at,float along,float n){return smoothstep(.0045,.0015,abs(d-at)-.0075)*step(.36,fract(along*n));}`;
const mir=(c,f)=>{f();c.save();c.scale(-1,1);f();c.restore()};
function emblem(c){mir(c,()=>{blade(c,.0,.24,1.08,.76,.34,.140,0);blade(c,0,.22,.50,.94,.60,.155,0);blade(c,0,.18,-.06,.88,.66,.150,0);blade(c,0,.12,-.68,.62,.42,.120,0);
 c.save();c.lineWidth=.125;c.lineCap='round';c.beginPath();c.moveTo(.0,-.74);c.bezierCurveTo(.22,-.98,.62,-.96,.70,-.66);c.bezierCurveTo(.74,-.46,.50,-.40,.46,-.58);c.stroke();c.restore()});
 blade(c,0,.24,1.5708,.74,0,.125,0);c.beginPath();c.moveTo(-.16,-.80);c.quadraticCurveTo(-.085,-.35,-.065,.24);c.lineTo(.065,.24);c.quadraticCurveTo(.085,-.35,.16,-.80);c.quadraticCurveTo(0,-.92,-.16,-.80);c.fill();c.beginPath();c.arc(0,.22,.085,0,7);c.fill()}
function checks(c){for(let i=0;i<3;i++){const y=.62-i*.56;c.lineWidth=.055;c.strokeRect(-.72,y-.19,.38,.38);if(i<2){c.lineWidth=.10;c.lineCap='butt';c.beginPath();c.moveTo(-.66,y+.03);c.lineTo(-.54,y-.10);c.lineTo(-.28,y+.20);c.stroke()}c.fillRect(-.14,y+(i==1?.06:-.05),i==0?.78:.70,.10);if(i==1)c.fillRect(-.14,y-.16,.48,.10)}}
function frond(c){const n=5,R=[],y0=-.72,y1=.98;for(let i=0;i<n;i++){const t0=i/n,t1=(i+1)/n,w=t=>.56*Math.pow(Math.sin(Math.PI*Math.min(1,.13+.87*Math.pow(t,.80))),.75),Y=t=>y0+(y1-y0)*t;R.push([w(t0)*(i?.42:.35),Y(t0)]);R.push([w(t0+.10)*.92,Y(t0+.075)]);R.push([w(t1)*1.0+.02,Y(t1+.045)]);R.push([w(t1)*.42,Y(t1)])}
 c.beginPath();c.moveTo(.05,-.98);c.lineTo(.05,y0);for(const[x,y]of R)c.lineTo(x,Math.min(y,.985));c.lineTo(0,.99);for(const[x,y]of R.reverse())c.lineTo(-x,Math.min(y,.985));c.lineTo(-.05,y0);c.lineTo(-.05,-.98);c.closePath();c.fill()}
function paw(c){c.beginPath();c.moveTo(0,.10);c.bezierCurveTo(.34,.10,.62,-.30,.52,-.58);c.bezierCurveTo(.42,-.80,.20,-.66,0,-.66);c.bezierCurveTo(-.20,-.66,-.42,-.80,-.52,-.58);c.bezierCurveTo(-.62,-.30,-.34,.10,0,.10);c.fill();for(const[x,y,a,w,h]of[[-.66,.04,.45,.16,.25],[-.26,.46,.14,.17,.28],[.26,.46,-.14,.17,.28],[.66,.04,-.45,.16,.25]]){c.beginPath();c.ellipse(x,y,w,h,a,0,7);c.fill()}}
function ship(c){palm(c,-.04,-.62,1.28,.06,0,1.5);c.beginPath();c.ellipse(0,-.66,.62,.15,0,0,7);c.fill()}
function ticks(c,list){for(const[x,y,a,l]of list){c.save();c.translate(x,y);c.rotate(a);const g=c.createLinearGradient(0,0,0,l);g.addColorStop(0,'#fff0a8');g.addColorStop(1,'#f0ae3c');c.beginPath();c.moveTo(-l*.29,0);c.lineTo(l*.29,0);c.lineTo(l*.15,l);c.lineTo(-l*.15,l);c.closePath();c.lineJoin='round';c.lineWidth=25;c.strokeStyle='#3a1a08';c.stroke();c.fillStyle=g;c.fill();c.lineWidth=5;c.strokeStyle='#ffd874';c.stroke();c.restore()}}
function star(c,x,y,r){const g=c.createRadialGradient(x,y,0,x,y,r*1.15);g.addColorStop(0,'rgba(255,196,84,.75)');g.addColorStop(.45,'rgba(240,150,40,.28)');g.addColorStop(1,'rgba(240,150,40,0)');c.fillStyle=g;c.beginPath();c.arc(x,y,r*1.15,0,7);c.fill();c.beginPath();for(let i=0;i<4;i++){const a=i*Math.PI/2,b=a+Math.PI/4;const p=(q,s)=>[x+Math.sin(q)*r*s,y-Math.cos(q)*r*s];i?0:c.moveTo(...p(a,1));c.quadraticCurveTo(...p(b,.13),...p(a+Math.PI/2,1))}c.closePath();const h=c.createRadialGradient(x,y,0,x,y,r);h.addColorStop(0,'#fffbe6');h.addColorStop(.5,'#ffe08a');h.addColorStop(1,'#e79a35');c.fillStyle=h;c.fill()}
const SC={
crate:{yaw:.52,pitch:.40,half:1.36,oy:.17,ox:.05,line:1.15,o1:9,o2:19,
 parts:{1:'wood',2:'wood',3:'wood',4:'dark',5:'woodd',6:'gold',7:'gold',10:'paper',11:'paper',12:'teal',13:'teal',14:'leaf',15:'leafd',16:'orange',17:'leafd',18:'teal',19:'gold',20:'teal',21:'gold',22:'rope'},
 tex:[emblem,checks,ship,frond],
 glsl:`vec3 P1(vec3 p){return rz(-.17)*rx(.16)*(p-vec3(.27,.56,-.02));}vec3 R1(vec3 p){return rz(.30)*rx(.06)*(p-vec3(-.40,.46,-.16));}
 vec3 C1(vec3 p){return rx(-.34)*ry(-.14)*(p-vec3(.58,-.36,.84));}vec3 C2(vec3 p){return rx(-1.5708)*(p-vec3(.98,-.545,.62));}
 float map(vec3 p,out int id){float d=1e9;id=0;vec3 q=p-vec3(0,-.10,0);
  vec3 b=vec3(.80,.46,.52);float o=box(q,b,.02),in_=box(q-vec3(0,.12,0),b-vec3(.07,.02,.07),.01);float sl=(q.y+.46)/.307;float sh=max(o,-in_);sh=max(sh,-(abs(fract(sl+.5)-.5)*.307-.006));
  if(sh<d){d=sh;id=q.y>.40&&in_<.02?1:1+int(clamp(floor(sl),0.,2.));}
  U(max(in_,q.y-.10),4)
  vec3 c=vec3(abs(q.x)-.76,q.y,abs(q.z)-.48);U(box(c,vec3(.085,.49,.085),.02),5)
  vec3 g=vec3(abs(q.x)-.80,abs(q.y)-.43,abs(q.z)-.52);U(max(box(g,vec3(.10,.075,.10),.02),-box(g+vec3(.12,0,.12),vec3(.12,.2,.12),0.)),6)
  vec3 e=q-vec3(-.02,-.01,.545);U(chis(T2(0,e.xy/.43)*.43,e.z,.060),7)
  vec3 s=P1(p);s.z+=.22*s.x*s.x;float to=.012*sin(s.y*19.)+.008*sin(s.y*47.);U(box(s,vec3(.36+to,.60,.012),.006),10)
  vec3 r=s-vec3(0,.60,-.055);U(max(abs(length(r.yz)-.052)-.012,abs(r.x)-.36),11)
  vec3 k=R1(p);U(cylY(k,.185,.60,.015),12)U(max(abs(length(k.xz-vec2(.0,.0))-.10)-.018,abs(k.y-.603)-.012),13)U(torus((k-vec3(0,.18,0)).xzy,.19,.028),22)
  for(int i=0;i<3;i++){float f=float(i);vec3 l=rz(i==0?.95:i==1?-.30:-.98)*(p-vec3(i==2?.42:i==1?.34:-.42,.20,-.36+f*.03));l.y-=.58;l.z+=.25*l.y*l.y;float sc=.60;U(max(T2(3,l.xy/sc)*sc*.7,abs(l.z+.25*abs(l.x))-.012),i==1?15:14)}
  vec3 m=p-vec3(-.38,.40,.22);float an=atan(m.z,m.x);float rb=.035*abs(cos(an*4.));U((ell(m,vec3(.285,.225,.285)+rb)) *.8,16)U(cap(m,vec3(0,.17,0),vec3(.05,.33,.04),.045,.030),17)
  vec3 c1=C1(p);U(ext(oct(c1.xy,.25),c1.z,.035,.012),19)U(ext(oct(c1.xy,.20),c1.z,.041,.004),18)U(chis(T2(2,c1.xy/.17)*.17,c1.z-.040,.016),21)
  vec3 c2=C2(p);U(ext(oct(c2.xy,.22),c2.z,.035,.012),19)U(ext(oct(c2.xy,.175),c2.z,.041,.004),18)
  return d;}
 vec2 deco(vec3 p,int id,vec3 n){if(id==10){vec3 s=P1(p);vec2 u=s.xy/vec2(.34,.34)-vec2(0,.55);float m=smoothstep(.012,-.012,T2(1,u*.92));return vec2(1.,m*.92);}
  if(id<=3){vec3 q=p;float g=sin(q.y*70.+3.*sin(q.x*5.+q.z*5.)+float(id)*2.);return vec2(5.,smoothstep(.93,1.,g)*.8);}
  if(id==12){vec3 k=R1(p);float a=atan(k.z,k.x);float w=abs(sin(a*3.+k.y*9.));return vec2(4.,smoothstep(.12,.05,w)*.35);}return vec2(0);}`,
 under:c=>star(c,900,300,94),over:c=>ticks(c,[[92,372,-1.12,84],[128,262,-.80,100],[214,180,-.46,104]])},
ledger:{yaw:-.48,pitch:.32,half:1.38,ox:.02,oy:.09,line:1.15,light:[-.42,.64,.84],
 parts:{1:'leather',2:'paper',3:'leather',4:'gold',5:'gold',6:'leather',7:'gold',8:'paper',9:'paper',10:'teal',11:'gold',12:'gold',13:'teal',14:'leaf',15:'leafd'},
 tex:[emblem,checks,ship,frond],
 glsl:`vec3 P1(vec3 p){return rz(-.13)*(p-vec3(.20,.60,.0));}vec3 C1(vec3 p){return rx(-.30)*ry(.36)*(p-vec3(.66,-.80,.48));}
 float map(vec3 p,out int id){float d=1e9;id=0;vec3 q=p-vec3(0,-.10,0);
  float zz=abs(q.z)-.20;U(box(vec3(q.x-.02,q.y,zz),vec3(.70,.88,.035),.02),1)
  vec3 s=q-vec3(-.66,0,0);float rib=.018*smoothstep(.045,.03,abs(abs(abs(q.y)-.30)-.30+.02));U(max(cylY(s,.235+rib,.88,.02),q.x+.60),3)
  U(box(q-vec3(.0,0,0),vec3(.66,.83,.175),.01),2)
  vec3 c=vec3(q.x-.70,abs(q.y)-.88,abs(q.z)-.20);float tr=dot(vec2(-c.x,-c.y),vec2(.70711))-.17;U(max(box(c+vec3(.10,.10,0),vec3(.115,.115,.052),.015),tr),4)
  vec3 e=q-vec3(-.02,.05,.238);U(chis(T2(0,e.xy/.46)*.46,e.z,.060),5)
  U(box(q-vec3(.0,-.55,.0),vec3(.735,.075,.262),.03),6)
  vec3 b=q-vec3(.18,-.55,.285);U(max(box(b,vec3(.12,.125,.024),.012),-box(b,vec3(.068,.070,.1),.0)),7)U(box(b-vec3(-.03,0,.012),vec3(.10,.016,.016),.006),7)
  vec3 t=P1(p);t.z+=.20*t.x*t.x;float to=.012*sin(t.y*19.)+.008*sin(t.y*47.);U(box(t,vec3(.36+to,.52,.012),.006),8)vec3 r=t-vec3(0,.52,-.050);U(max(abs(length(r.yz)-.050)-.012,abs(r.x)-.36),9)
  vec3 c1=C1(p);U(ext(oct(c1.xy,.27),c1.z,.038,.012),12)U(ext(oct(c1.xy,.215),c1.z,.044,.004),13)U(chis(T2(2,c1.xy/.18)*.18,c1.z-.043,.017),11)
  for(int i=0;i<2;i++){vec3 l=rz(i==0?.62:.16)*(p-vec3(-.36+.14*float(i),.42,-.06));l.y-=.50;l.z+=.25*l.y*l.y;U(max(T2(3,l.xy/.54)*.54*.7,abs(l.z+.25*abs(l.x))-.012),i==0?14:15)}
  return d;}
 vec2 deco(vec3 p,int id,vec3 n){vec3 q=p-vec3(0,-.10,0);if(id==8){vec3 s=P1(p);vec2 u=s.xy/vec2(.33)-vec2(0,.52);return vec2(1.,smoothstep(.012,-.012,T2(1,u*.94))*.92);}
  if(id==1&&n.z>.6){float b=bx2(q.xy-vec2(.02,0),vec2(.70,.88),.02);float al=abs(n.z)>0.&&abs(q.x-.02)>.70-.09?q.y:q.x;return vec2(2.,stitch(b,-.075,al,9.));}
  if(id==6&&n.z>.6)return vec2(2.,stitch(abs(q.y+.55),.050,q.x,9.));if(id==2)return vec2(3.,smoothstep(.5,.9,sin(q.z*190.))*.8);return vec2(0);}`,
 under:c=>star(c,900,292,94),over:c=>ticks(c,[[118,300,-1.10,84],[162,200,-.76,100],[254,126,-.40,106]])},
bell:{yaw:-.12,pitch:.34,half:1.24,oy:.07,ox:.0,line:1.15,
 parts:{1:'gold',2:'gold',3:'gold',4:'wood',5:'woodd',6:'gold',7:'leaf',8:'leafd',9:'paper',10:'paper',11:'gold',12:'teal',13:'gold'},
 tex:[emblem,checks,ship,frond,c=>{for(let i=0;i<9;i++)blade(c,0,-.86,.30+i*.3177,i%2?1.62:1.78,.10,.185,0)}],
 glsl:`vec3 P1(vec3 p){return rz(-.20)*rx(.05)*(p-vec3(.40,.44,-.62));}vec3 C1(vec3 p){return rx(-.26)*ry(.20)*(p-vec3(.74,-.60,.78));}
 float map(vec3 p,out int id){float d=1e9;id=0;vec3 q=p-vec3(-.08,-.10,0);
  U(cylY(q-vec3(0,-.66,0),.92,.10,.04),4)U(cylY(q-vec3(0,-.51,0),.80,.06,.03),5)
  vec3 k=q-vec3(0,-.36,0);float dm=max(ell(k,vec3(.70,.74,.70)),-k.y+.02);U(dm*.9,1)U(cylY(k-vec3(0,.02,0),.76,.055,.04),2)
  U(cylY(k-vec3(0,.80,0),.055,.09,.02),3)U(ell(k-vec3(0,.93,0),vec3(.125,.10,.125)),3)
  vec2 a=vec2(atan(k.x,k.z)*.60,k.y-.40);vec3 e=vec3(a,ell(k,vec3(.70,.74,.70)));if(k.z>0.)U(chis(T2(0,a/.31)*.31,e.z,.045),6)
  vec3 l=p-vec3(-.08,.40,-.46);l.z+=.10*l.y*l.y;U(chis(T2(4,l.xy/.86)*.86,l.z,.055),7)
  vec3 c1=C1(p);U(ext(oct(c1.xy,.27),c1.z,.038,.012),11)U(ext(oct(c1.xy,.215),c1.z,.044,.004),12)U(chis(T2(2,c1.xy/.18)*.18,c1.z-.043,.017),13)
  return d;}
 vec2 deco(vec3 p,int id,vec3 n){if(id==9){vec3 s=P1(p);vec2 u=s.xy/vec2(.33)-vec2(0,.62);return vec2(1.,smoothstep(.012,-.012,T2(1,u*.94))*.92);}
  if(id==4||id==5){vec3 q=p;float g=sin(q.y*80.+3.*sin(atan(q.x,q.z)*4.));return vec2(5.,smoothstep(.90,1.,g)*.8);}return vec2(0);}`,
 under:c=>star(c,910,118,84),over:c=>ticks(c,[[36,236,-1.05,66],[84,140,-.80,78],[170,66,-.52,80]])},

today:{yaw:-.1,pitch:.30,half:1.12,oy:-.02,line:2.7,parts:{1:'gold',2:'gold',3:'gold',4:'wood'},glsl:`float map(vec3 p,out int id){float d=1e9;id=0;vec3 k=p-vec3(0,-.38,0);U(max(ell(k,vec3(.70,.82,.70)),-k.y+.02)*.9,1)U(cylY(k,.80,.07,.05),2)U(cylY(k-vec3(0,.86,0),.075,.10,.02),3)U(ell(k-vec3(0,1.04,0),vec3(.17,.13,.17)),3)U(cylY(k-vec3(0,-.21,0),.88,.13,.05),4)return d;}vec2 deco(vec3 p,int id,vec3 n){return vec2(0);}`},
workshop:{yaw:.42,pitch:.36,half:1.22,oy:.07,line:2.7,parts:{1:'steel',2:'woodd',3:'wood',4:'gold',5:'steel'},glsl:`float map(vec3 p,out int id){float d=1e9;id=0;vec3 q=p-vec3(-.04,-.10,0);U(box(q-vec3(0,.08,0),vec3(.62,.13,.27),.03),1)U(cap(q*vec3(1,1.15,1),vec3(-.55,.10,0),vec3(-1.02,.17,0),.16,.03),1)float w=mix(.22,.42,smoothstep(.0,-.36,q.y));U(box(q-vec3(0,-.22,0),vec3(w,.20,w*.62),.03)*.8,1)U(cylY(q-vec3(0,-.62,0),.52,.22,.03),2)U(max(abs(cylY(q-vec3(0,-.62,0),.53,.05,.01)),-1.)-.012,4)
 vec3 h=rz(-.62)*(p-vec3(.26,.62,.12));U(cap(h,vec3(0,-.42,0),vec3(0,.42,0),.055,.065),3)U(box(h-vec3(0,.42,0),vec3(.30,.15,.15),.04),5)U(box(h-vec3(0,.42,0),vec3(.08,.165,.165),.02),4)return d;}vec2 deco(vec3 p,int id,vec3 n){return vec2(0);}`},
list:{yaw:.22,pitch:.10,half:1.10,line:2.7,parts:{1:'paper',2:'paper',3:'gold'},tex:[checks],glsl:`vec3 P(vec3 p){return rz(-.10)*p;}float map(vec3 p,out int id){float d=1e9;id=0;vec3 s=P(p);s.z+=.12*s.x*s.x;U(box(s,vec3(.62,.80,.02),.01),1)U(cylX(s-vec3(0,.80,.05),.125,.72,.03),2)U(cylX(s-vec3(0,-.80,.05),.125,.72,.03),2)vec3 e=vec3(abs(s.x)-.74,abs(s.y)-.80,s.z-.05);U(cylX(e,.085,.06,.03),3)return d;}vec2 deco(vec3 p,int id,vec3 n){if(id!=1)return vec2(0);vec3 s=P(p);return vec2(1.,smoothstep(.012,-.012,T2(0,s.xy/.60)));}`},
island:{yaw:.1,pitch:.34,half:1.20,oy:-.02,line:2.7,parts:{1:'sand',2:'water',3:'wood',4:'leaf',5:'leafd',6:'thatch',7:'woodd',8:'leaf'},tex:[c=>{c.beginPath();c.moveTo(-.9,0);c.quadraticCurveTo(0,.42,.95,0);c.quadraticCurveTo(0,-.42,-.9,0);c.fill()}],glsl:`float map(vec3 p,out int id){float d=1e9;id=0;U(cylY(p-vec3(0,-.74,0),1.0+.02*sin(atan(p.z,p.x)*9.),.10,.05),2)U(ell(p-vec3(0,-.66,0),vec3(.80,.24,.72)),1)U(ell(p-vec3(-.12,-.52,-.05),vec3(.56,.20,.50)),8)
 vec3 q=p-vec3(-.10,0,-.06);float b=.16*(q.y+.45)*(q.y+.45);U(cylY(q-vec3(b,.05,0),.085-.03*q.y,.55,.02)*.85,3)vec3 c=q-vec3(b+.02,.62,0);for(int i=0;i<7;i++){float a=float(i)*.8976+.35;vec3 l=ry(a)*c;l.y+=.62*l.x*l.x-.30*l.x;if(l.x>-.05)U(max(T2(0,(l.xz-vec2(.38,0))/vec2(.40,.52))*.36,abs(l.y+.35*abs(l.z))-.022)*.62,i%2==0?4:5)}
 vec3 h=p-vec3(.46,-.38,.22);U(cylY(h,.19,.16,.01),7)U(coneY(h-vec3(0,.27,0),.32,.02,.15),6)return d;}vec2 deco(vec3 p,int id,vec3 n){return vec2(0);}`},
pasture:{yaw:.30,pitch:.14,half:1.10,line:2.7,parts:{1:'gold',2:'leather',3:'cream'},tex:[paw],glsl:`float map(vec3 p,out int id){float d=1e9;id=0;vec3 q=p;U(cylZ(q,.90,.12,.05),1)U(cylZ(q-vec3(0,0,.03),.76,.12,.02),2)U(chis(T2(0,(q.xy-vec2(0,.04))/.60)*.60,q.z-.145,.09),3)return d;}vec2 deco(vec3 p,int id,vec3 n){return vec2(0);}`},
farm:{yaw:.16,pitch:.10,half:1.10,ox:.06,line:2.7,parts:{1:'steel',2:'wood',3:'gold',4:'gold'},tex:[c=>{c.beginPath();c.moveTo(-.02,-.52);c.bezierCurveTo(-.95,-.30,-1.0,.92,.10,.96);c.bezierCurveTo(.55,.96,.82,.70,.90,.36);c.bezierCurveTo(.60,.66,.20,.70,-.08,.50);c.bezierCurveTo(-.42,.24,-.34,-.24,.12,-.36);c.closePath();c.fill()},c=>{c.beginPath();for(let i=0;i<10;i++){const a=i*Math.PI/5,r=i%2?.40:.96;i?c.lineTo(Math.sin(a)*r,Math.cos(a)*r):c.moveTo(0,r)}c.closePath();c.fill()}],glsl:`float map(vec3 p,out int id){float d=1e9;id=0;vec3 q=rz(.30)*(p-vec3(-.02,.10,0));U(chis(T2(0,(q.xy-vec2(0,.16))/.80)*.80,q.z,.075),1)U(cap(q,vec3(.06,-.24,0),vec3(.16,-.98,0),.085,.105),2)U(cylY(rz(.13)*(q-vec3(.07,-.30,0)),.12,.06,.02),3)vec3 s=p-vec3(.52,-.34,.22);U(chis(T2(1,s.xy/.40)*.40,s.z,.12),4)return d;}vec2 deco(vec3 p,int id,vec3 n){return vec2(0);}`},
goals:{yaw:.18,pitch:.20,half:1.26,oy:.06,line:2.7,parts:{1:'stone',2:'stone',3:'wood',4:'red',5:'gold',6:'leaf'},glsl:`float map(vec3 p,out int id){float d=1e9;id=0;vec3 q=p-vec3(-.02,-.56,0);float a=atan(q.z,q.x);float r=.07*sin(a*3.+1.+q.y*2.);U((coneY(q,.90,.20,.36)+r)*.6,1)U(ell(q-vec3(-.45,-.30,.42),vec3(.34,.22,.30)),6)U(ell(q-vec3(.50,-.30,.40),vec3(.30,.20,.28)),6)
 vec3 f=p-vec3(-.22,.28,0);U(cylY(f,.055,.72,.02),3)U(length(f-vec3(0,.76,0))-.10,5)vec3 w=f-vec3(.40,.36,.0);w.z+=.10*sin(w.x*6.);float nt=.36-w.x-.0;U(max(box(w,vec3(.44,.27,.030),.01),(.24-abs(w.y)*1.0)-(.46-w.x)-.0)*.7,4)return d;}vec2 deco(vec3 p,int id,vec3 n){return vec2(0);}`},
quests:{yaw:.30,pitch:.30,half:1.08,line:2.7,parts:{1:'paper',2:'paper',3:'red',4:'red',5:'gold'},tex:[c=>{palm(c,-.05,-.55,1.3,.05,0,1.5)}],glsl:`float map(vec3 p,out int id){float d=1e9;id=0;vec3 q=rz(.52)*p;U(cylX(q,.30,.86,.03),1)U(max(abs(length(q.yz-vec2(.02,.0))-.17)-.025,abs(q.x)-.885),2)U(cylX(q,.325,.17,.02),3)vec3 s=q-vec3(0,-.02,.34);float a=atan(s.y,s.x);U(cylZ(s,.29+.02*sin(a*7.),.07,.04)*.9,4)U(cylZ(s-vec3(0,0,.03),.19,.055,.02),4)return d;}vec2 deco(vec3 p,int id,vec3 n){return vec2(0);}`},
history:{yaw:.25,pitch:.26,half:1.20,line:2.7,parts:{1:'wood',2:'gold',3:'glass',4:'sand',5:'wood'},glsl:`float map(vec3 p,out int id){float d=1e9;id=0;vec3 q=rz(-.10)*p;vec3 m=vec3(q.x,abs(q.y),q.z);U(cylY(m-vec3(0,.86,0),.62,.09,.04),1)U(cylY(m-vec3(0,.735,0),.54,.035,.02),2)for(int i=0;i<4;i++){float a=float(i)*1.5708+.55;U(cylY(q-vec3(cos(a)*.52,0,sin(a)*.52),.055,.80,.01),5)}
 float r=mix(.07,.42,smoothstep(.02,.42,m.y));float g=length(q.xz)-r;U(max(g,abs(q.y)-.72)*.55,q.y>.0?(q.y<.34?4:3):(q.y<-.30?4:3))return d;}vec2 deco(vec3 p,int id,vec3 n){return vec2(0);}`},
settings:{yaw:.34,pitch:.20,half:1.10,line:2.7,parts:{1:'gold',2:'woodd',3:'gold'},glsl:`float map(vec3 p,out int id){float d=1e9;id=0;float a=atan(p.y,p.x),r=length(p.xy);float th=.5+.5*cos(a*8.);float R=mix(.66,.90,smoothstep(.38,.60,th));U(max(max(r-R,abs(p.z)-.15),-(r-.30))*.7-.015,1)U(max(max(r-.52,-(r-.34)),abs(p.z)-.19)*.9,3)U(cylZ(p,.27,.10,.02),2)return d;}vec2 deco(vec3 p,int id,vec3 n){return vec2(0);}`},
crops:{yaw:.1,pitch:.24,half:1.10,oy:.06,line:2.7,parts:{1:'orange',2:'leafd',3:'leaf',5:'orange'},tex:[frond],glsl:`float map(vec3 p,out int id){float d=1e9;id=0;vec3 m=p-vec3(0,-.22,0);float an=atan(m.z,m.x);float rb=.085*abs(cos(an*4.));U((ell(m,vec3(.84,.64,.84)+rb*.5)+rb)*.7,int(mod(floor(an*8./6.2831853+8.),2.))==0?1:5)U(cap(m,vec3(0,.42,0),vec3(.14,.90,.05),.13,.09),2)
 for(int i=0;i<2;i++){float s=i==0?1.:-1.;vec3 l=rz(s*1.12)*(m-vec3(-s*.02,.58,.06));l.y-=.46;l.z+=.4*l.y*l.y;U(max(bx2(l.xy,vec2(.22*(1.-.9*l.y*l.y*3.),.46),.05)*.6,abs(l.z+.3*abs(l.x))-.03)*.8,3)}return d;}vec2 deco(vec3 p,int id,vec3 n){return vec2(0);}`},
granary:{yaw:.36,pitch:.22,half:1.12,oy:.02,line:2.7,parts:{1:'wood',2:'thatch',3:'thatch',4:'dark',5:'woodd',6:'stone'},glsl:`float map(vec3 p,out int id){float d=1e9;id=0;vec3 q=p-vec3(0,-.42,0);U(cylY(q,.58,.40,.02),1)float a=atan(q.z,q.x);U((coneY(p-vec3(0,.24,0),.92,.42,.24)+.02*sin(a*26.))*.8,2)U((coneY(p-vec3(0,.64,0),.56,.05,.28)+.016*sin(a*20.))*.8,3)vec3 b=ry(-.36)*q;U(box(b-vec3(0,-.10,.56),vec3(.20,.31,.06),.03),4)U(max(box(b-vec3(0,-.08,.58),vec3(.27,.36,.05),.02),-box(b-vec3(0,-.14,.58),vec3(.19,.35,.3),.0)),5)U(cylY(q-vec3(0,-.42,0),.70,.07,.03),6)return d;}vec2 deco(vec3 p,int id,vec3 n){if(id==1){float a=atan(p.z,p.x);return vec2(3.,smoothstep(.90,.99,sin(a*22.))*.7);}return vec2(0);}`},
cowries:{yaw:.0,pitch:.0,half:1.10,line:2.7,parts:{1:'gold',2:'teal',3:'gold',4:'gold',5:'leaf',6:'gold'},tex:[ship],glsl:`float map(vec3 p,out int id){float d=1e9;id=0;vec3 a=ry(.45)*rx(.12)*(p-vec3(.30,.26,-.30));U(ext(oct(a.xy,.62),a.z,.09,.03),4)U(ext(oct(a.xy,.49),a.z,.105,.01),5)vec3 b=ry(.30)*rx(.10)*(p-vec3(-.24,-.20,.22));U(ext(oct(b.xy,.72),b.z,.09,.03),1)U(ext(oct(b.xy,.58),b.z,.105,.01),2)U(chis(T2(0,(b.xy-vec2(0,.02))/.48)*.48,b.z-.10,.05),3)return d;}vec2 deco(vec3 p,int id,vec3 n){return vec2(0);}`},
};
