// DUO NUTRI — protótipo (HTML/CSS/JS puro)
const state = { gl: null, raf: 0, t1: 0, t2: 0, cart: 0 };

function startGL(cv){
    const gl = cv.getContext('webgl', { antialias: true, premultipliedAlpha: true, alpha: true });
    if (!gl) return;
    const dpr = Math.min(window.devicePixelRatio || 1, 2);
    const size = () => { const w = cv.clientWidth, h = cv.clientHeight; cv.width = Math.round(w * dpr); cv.height = Math.round(h * dpr); gl.viewport(0, 0, cv.width, cv.height); return w / h; };
    let aspect = size();
    const VS = 'attribute vec3 p;attribute vec3 n;attribute vec3 tg;attribute vec2 uv;attribute float m;uniform mat4 P;uniform mat4 M;varying vec3 vN;varying vec3 vT;varying vec3 vP;varying vec2 vUv;varying float vM;void main(){vec4 w=M*vec4(p,1.);vP=w.xyz;vN=mat3(M)*n;vT=mat3(M)*tg;vUv=uv;vM=m;gl_Position=P*vec4(w.x,w.y,w.z-9.5,1.);}';
    const FS = 'precision highp float;uniform sampler2D T;varying vec3 vN;varying vec3 vT;varying vec3 vP;varying vec2 vUv;varying float vM;'
      + 'vec3 env(vec3 d){vec3 c=mix(vec3(.46,.49,.54),vec3(.97,.98,.99),smoothstep(-.8,.7,d.y));c+=vec3(1.)*.85*exp(-pow((d.x-.6)*4.5,2.))*smoothstep(-.6,.3,d.y);c+=vec3(.78,.85,.95)*.45*exp(-pow((d.x+.75)*3.5,2.));c-=vec3(.25)*exp(-pow(d.y*5.,2.))*.3;return clamp(c,0.,1.2);}'
      + 'void main(){vec3 N=normalize(vN);vec3 V=normalize(vec3(0.,0.,9.5)-vP);float mask=0.;vec3 base=vec3(.84,.86,.89);'
      + 'if(vM<.5){mask=texture2D(T,vUv).a;float b=fract(sin(floor(vUv.y*700.)*43.17)*43758.5453);base*=.93+.09*b;}'
      + 'else if(vM<1.5){float r=sin(vUv.x*6.2831*80.);N=normalize(N+normalize(vT)*r*.35);base=vec3(.74,.76,.80);}'
      + 'else if(vM<2.5){float b=fract(sin(floor(length(vUv)*500.)*12.9)*43758.5);base=vec3(.80,.82,.85)*(.95+.06*b);}'
      + 'else{base=vec3(.18,.19,.21);}'
      + 'vec3 R=reflect(-V,N);float fr=pow(1.-max(dot(N,V),0.),3.);vec3 metal=env(R)*base+fr*.18;'
      + 'vec3 L=normalize(vec3(.5,.8,.7));float df=max(dot(N,L),0.);vec3 ink=vec3(.08,.09,.11)*(.5+.5*df)+env(R)*.05;'
      + 'gl_FragColor=vec4(mix(metal,ink,mask),1.);}';
    const sh = (t, src) => { const o = gl.createShader(t); gl.shaderSource(o, src); gl.compileShader(o); return o; };
    const pr = gl.createProgram(); gl.attachShader(pr, sh(gl.VERTEX_SHADER, VS)); gl.attachShader(pr, sh(gl.FRAGMENT_SHADER, FS)); gl.linkProgram(pr); gl.useProgram(pr);
    const D = [], S = 120, TAU = Math.PI * 2;
    const V = (x,y,z,nx,ny,nz,tx,ty,tz,u,v,m) => D.push(x,y,z,nx,ny,nz,tx,ty,tz,u,v,m);
    const side = (r, y0, y1, m) => { for (let i = 0; i < S; i++) { const a0 = (i / S - .5) * TAU, a1 = ((i + 1) / S - .5) * TAU; const q = [[a0, i / S], [a1, (i + 1) / S]];
      const pt = (k, y, v) => { const a = q[k][0]; V(r*Math.sin(a), y, r*Math.cos(a), Math.sin(a), 0, Math.cos(a), Math.cos(a), 0, -Math.sin(a), q[k][1], v, m); };
      pt(0,y0,0); pt(1,y0,0); pt(1,y1,1); pt(0,y0,0); pt(1,y1,1); pt(0,y1,1); } };
    const ring = (r0, r1, y, up, m) => { const ny = up ? 1 : -1; for (let i = 0; i < S; i++) { const a0 = i / S * TAU, a1 = (i + 1) / S * TAU;
      const pt = (r, a) => V(r*Math.sin(a), y, r*Math.cos(a), 0, ny, 0, 1, 0, 0, r*Math.sin(a), r*Math.cos(a), m);
      pt(r0,a0); pt(r1,a0); pt(r1,a1); pt(r0,a0); pt(r1,a1); pt(r0,a1); } };
    side(1, -1.25, 1.25, 0); ring(0, 1, -1.25, false, 2); ring(.9, 1, 1.25, true, 2);
    side(.9, 1.25, 1.31, 3); side(.95, 1.31, 1.82, 1); ring(.95, .985, 1.31, false, 3); ring(0, .95, 1.82, true, 2);
    const buf = gl.createBuffer(); gl.bindBuffer(gl.ARRAY_BUFFER, buf); gl.bufferData(gl.ARRAY_BUFFER, new Float32Array(D), gl.STATIC_DRAW);
    const at = (nm, sz, off) => { const l = gl.getAttribLocation(pr, nm); if (l < 0) return; gl.enableVertexAttribArray(l); gl.vertexAttribPointer(l, sz, gl.FLOAT, false, 48, off * 4); };
    at('p',3,0); at('n',3,3); at('tg',3,6); at('uv',2,9); at('m',1,11);
    const tex = gl.createTexture(); gl.bindTexture(gl.TEXTURE_2D, tex);
    gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA, 1, 1, 0, gl.RGBA, gl.UNSIGNED_BYTE, new Uint8Array([0,0,0,0]));
    gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, gl.LINEAR); gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_S, gl.CLAMP_TO_EDGE); gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_T, gl.CLAMP_TO_EDGE);
    const img = new Image();
    img.onload = () => { if (!state.gl) return; const c = document.createElement('canvas'); c.width = 2048; c.height = 816; const x = c.getContext('2d');
      const lw = 470, lh = lw * img.height / img.width, cx = 1024, cy = 430; x.drawImage(img, cx - lw / 2, cy - lh / 2, lw, lh);
      x.fillStyle = '#fff'; x.beginPath(); x.roundRect ? x.roundRect(cx - lw / 2, cy - lh / 2 - 70, 150, 9, 4) : x.rect(cx - lw / 2, cy - lh / 2 - 70, 150, 9); x.fill();
      gl.bindTexture(gl.TEXTURE_2D, tex); gl.pixelStorei(gl.UNPACK_FLIP_Y_WEBGL, true); gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA, gl.RGBA, gl.UNSIGNED_BYTE, c); };
    img.src = 'assets/logo-light.png';
    gl.enable(gl.DEPTH_TEST); gl.clearColor(0, 0, 0, 0);
    const uP = gl.getUniformLocation(pr, 'P'), uM = gl.getUniformLocation(pr, 'M');
    let ax = 0, ay = 0, last = performance.now(); const t0 = last;
    const frame = (now) => {
      if (!state.gl) return;
      if (cv.width !== Math.round(cv.clientWidth * dpr)) aspect = size();
      const dt = Math.min((now - last) / 1000, .05); last = now; const t = (now - t0) / 1000;
      const k = Math.min(Math.max((t - 1.2) / 2, 0), 1), e = k * k * (3 - 2 * k);
      ay += dt * .7 * e; ax += dt * .45 * e;
      const f = 1 / Math.tan(14 * Math.PI / 180), nr = .1, fa = 50;
      gl.uniformMatrix4fv(uP, false, new Float32Array([f / aspect,0,0,0, 0,f,0,0, 0,0,(fa+nr)/(nr-fa),-1, 0,0,2*fa*nr/(nr-fa),0]));
      const cx = Math.cos(ax), sx = Math.sin(ax), cy = Math.cos(ay), sy = Math.sin(ay), ty = -.285;
      const m = [cy, sx*sy, -cx*sy, 0, 0, cx, sx, 0, sy, -sx*cy, cx*cy, 0, 0, 0, 0, 1];
      m[12] = m[4]*ty; m[13] = m[5]*ty; m[14] = m[6]*ty;
      gl.uniformMatrix4fv(uM, false, new Float32Array(m));
      gl.clear(gl.COLOR_BUFFER_BIT | gl.DEPTH_BUFFER_BIT); gl.drawArrays(gl.TRIANGLES, 0, D.length / 12);
      state.raf = requestAnimationFrame(frame);
    };
    state.gl = gl; state.raf = requestAnimationFrame(frame);
  }

function stopGL(){ cancelAnimationFrame(state.raf); state.gl = null; }

// ---------- Abertura 3D ----------
const intro = document.getElementById('intro');
const canvas = document.getElementById('can3d');
function showIntro(){
  clearTimeout(state.t1); clearTimeout(state.t2);
  intro.classList.remove('is-leaving', 'is-gone');
  const bar = intro.querySelector('.dn-bar'); bar.style.animation = 'none'; void bar.offsetWidth; bar.style.animation = '';
  stopGL(); startGL(canvas);
  state.t1 = setTimeout(leaveIntro, 9000);
}
function leaveIntro(){
  clearTimeout(state.t1);
  intro.classList.add('is-leaving');
  state.t2 = setTimeout(() => { intro.classList.add('is-gone'); stopGL(); }, 900);
}
document.getElementById('enter-site').addEventListener('click', leaveIntro);
document.getElementById('replay-intro').addEventListener('click', () => { window.scrollTo(0, 0); showIntro(); });
showIntro();

// ---------- Filtros de produtos ----------
document.querySelectorAll('.dn-filter').forEach((btn) => btn.addEventListener('click', () => {
  const f = btn.dataset.filter;
  document.querySelectorAll('.dn-filter').forEach((b) => b.classList.toggle('is-active', b === btn));
  document.querySelectorAll('.pcard').forEach((c) => c.classList.toggle('is-hidden', f !== 'todos' && c.dataset.cat !== f));
}));

// ---------- Sacola ----------
document.querySelectorAll('[data-add]').forEach((b) => b.addEventListener('click', () => {
  state.cart += 1; document.getElementById('cart-count').textContent = state.cart;
}));

// ---------- Newsletter ----------
document.getElementById('news-form').addEventListener('submit', (e) => {
  e.preventDefault(); document.getElementById('news-btn').textContent = 'Inscrito ✓';
});
