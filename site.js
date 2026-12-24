// OrbiTz: a página é um dia. A rolagem move o relógio, o relógio move o céu, e a ilha mostra o que serve naquela hora.
(() => {
"use strict";
const $ = (s, r = document) => r.querySelector(s), $$ = (s, r = document) => [...r.querySelectorAll(s)];
const calmo = matchMedia("(prefers-reduced-motion: reduce)");
const lerp = (a, b, t) => a + (b - a) * t, clamp = (v, a = 0, b = 1) => Math.min(b, Math.max(a, v));
const suave = (a, b, v) => { const t = clamp((v - a) / (b - a)); return t * t * (3 - 2 * t); };
const raiz = document.documentElement;

/* ---------- Olhos: os mesmos contornos do app (Core/Motion/EyeBall.cs) ---------- */
const POSES = {
  aberto: [27,-9, 19.5,-3.6, 10.5,1.2, 2.6,5.2, 5.4,7.6, 9.6,9, 14,9, 21.5,9, 25.2,2.6],
  fechado: [26.8,-1.6, 20.5,1.9, 11,4, 3,4.6, 6.5,5, 10.5,5.2, 14,4.9, 19.5,4.3, 23.8,2],
  arregalado: [28,-11.5, 18.5,-8.6, 8.5,-2.2, 2.4,4.6, 4.6,8.4, 9,11, 14,11, 22.5,11, 26.6,3],
  risada: [27.4,-7.2, 19.5,-3.8, 10.5,.4, 2.6,6, 7.4,4, 11.8,2.1, 16.6,2.1, 22,2.1, 26.4,3.8],
  alegre: [27.4,.6, 23.4,-13.2, 9,-12.2, 2.8,4.8, 6.6,-.6, 10.6,-2.6, 15,-2.6, 20,-2.6, 24.2,-1.6]
};
class Olhos {
  constructor(svg) { this.p = $$("path", svg); this.v = POSES.aberto.slice(); this.pose = "aberto"; this.pisca = 2; this.t = 0; this.desenha(1); }
  passo(dt) {
    this.t += dt;
    const alvo = POSES[this.pose], k = 1 - Math.exp(-dt * 13);
    for (let i = 0; i < 18; i++) this.v[i] = lerp(this.v[i], alvo[i], k);
    this.pisca -= dt;
    if (this.pisca < -.17) this.pisca = 2.4 + Math.random() * 3.6;
    this.desenha(this.pisca < 0 ? 1 - .96 * Math.sin(-this.pisca / .17 * Math.PI) : 1);
  }
  desenha(abre) {
    const f = POSES.fechado, q = this.v.map((x, i) => lerp(f[i], x, clamp(abre)));
    [-1, 1].forEach((lado, n) => {
      const c = i => (q[i * 2] * lado).toFixed(2) + " " + q[i * 2 + 1].toFixed(2);
      this.p[n].setAttribute("d", `M${c(0)}C${c(1)} ${c(2)} ${c(3)}C${c(4)} ${c(5)} ${c(6)}C${c(7)} ${c(8)} ${c(0)}Z`);
    });
  }
}

/* ---------- Ilha: molas do estilo "Fluida" (Core/AnimProfiles.cs) ---------- */
const ilha = $("#ilha"), casco = $(".casco"), paineis = Object.fromEntries($$(".painel").map(p => [p.dataset.painel, p]));
const mola = (v, k, c) => ({ v, a: v, s: 0, k, c });
const forma = { w: mola(132, 320, 28), h: mola(36, 250, 25), r: mola(18, 260, 26) };
const RAIO = { pilula: 18, aviso: 43, orb: 40 };
let estado = "", escala = 1, soltaEm = 0;
function mede() {
  escala = innerWidth <= 640 ? Math.min(1, (innerWidth - 16) / 356) : clamp(Math.min(innerWidth / 1180, innerHeight / 760), .86, 1.24);
  ilha.style.setProperty("--k", escala);
  if (estado) alvo();
}
function alvo() {
  const p = paineis[estado], k = estado === "pilula" ? 1 : escala;
  ilha.style.setProperty("--k", k);
  forma.w.a = p.offsetWidth * k; forma.h.a = p.offsetHeight * k; forma.r.a = (RAIO[estado] || 34) * k;
  if (calmo.matches) for (const m of Object.values(forma)) { m.v = m.a; m.s = 0; }
  veste(); acorda();
}
function vai(novo) {
  if (novo === estado) return;
  const abre = estado === "pilula";
  estado = novo; ilha.dataset.estado = novo;
  for (const [nome, p] of Object.entries(paineis)) { const v = nome === novo; p.classList.toggle("vivo", v); p.inert = !v; }
  // Recolher é mais firme que abrir, como no app.
  [forma.w.k, forma.w.c] = abre || novo !== "pilula" ? [320, 28] : [340, 30];
  [forma.h.k, forma.h.c] = abre || novo !== "pilula" ? [250, 25] : [340, 32];
  alvo();
}
function veste() {
  casco.style.width = forma.w.v.toFixed(2) + "px"; casco.style.height = forma.h.v.toFixed(2) + "px"; casco.style.borderRadius = Math.max(0, forma.r.v).toFixed(2) + "px";
}
function molas(dt) {
  let vivo = false;
  for (const m of Object.values(forma)) {
    for (let i = 0; i < 4; i++) { const h = dt / 4; m.s += (m.k * (m.a - m.v) - m.c * m.s) * h; m.v += m.s * h; }
    if (Math.abs(m.a - m.v) > .05 || Math.abs(m.s) > .5) vivo = true; else { m.v = m.a; m.s = 0; }
  }
  if (vivo) veste();
  return vivo;
}
const olhosIlha = new Olhos($(".olhos svg")), olhosOrb = new Olhos($("#orb-olhos svg"));

/* ---------- Conteúdo dos painéis ---------- */
const agora = new Date(), dias = ["D", "S", "T", "Q", "Q", "S", "S"];
const formato = new Intl.DateTimeFormat("pt-BR", { weekday: "short", day: "numeric", month: "short" });
const maisDias = n => { const d = new Date(agora); d.setDate(d.getDate() + n); return d; };
const SOL = $(".clima path").getAttribute("d"), LUA = "M12 3a6.5 6.5 0 0 0 9 9 9 9 0 1 1-9-9Z";
let fase = -1;
// O cartão do dia segue a hora: a reunião passa, anoitece, e depois da meia-noite já é amanhã.
function cartoes(h) {
  const n = h >= 24 ? 3 : h >= 19 ? 2 : h >= 15.5 ? 1 : 0;
  if (n === fase) return;
  fase = n;
  const hoje = n === 3 ? 1 : 0, t = formato.format(maisDias(hoje)).replace(/\./g, "").replace(/ de /g, " ");
  $$(".data").forEach(e => e.textContent = t[0].toUpperCase() + t.slice(1));
  $(".semana").innerHTML = [-2, -1, 0, 1, 2].map(i => { const d = maisDias(hoje + i); return `<span class="${i ? "" : "hoje"}">${dias[d.getDay()]} ${d.getDate()}</span>`; }).join("");
  $(".agenda b").textContent = n ? "Dentista" : "Reunião de equipe";
  $(".agenda small").textContent = ["14:30, sala 2", "amanhã, 10:00", "amanhã, 10:00", "hoje, 10:00"][n];
  $(".clima path").setAttribute("d", n === 2 ? LUA : SOL);
  $(".clima b").textContent = ["24°", "26°", "18°", "19°"][n]; $(".clima small").textContent = n === 2 ? "Céu limpo" : "Sol entre nuvens";
}
cartoes(8);
$(".blocos").innerHTML = "<i></i>".repeat(12);
$(".voz").innerHTML = `<span>${"<i></i>".repeat(11)}</span><span>${"<i></i>".repeat(11)}</span>`;
const barras = $$(".voz i"), blocos = $$(".blocos i"), conta = $(".conta");
const pinta = s => blocos.forEach((b, i) => b.classList.toggle("on", i < Math.ceil(s / 300)));
let foco = 1500; pinta(foco);
$(".agua").addEventListener("click", e => {
  const n = $(".agua i"), c = +n.textContent % 8 + 1; n.textContent = c; e.currentTarget.style.setProperty("--copos", c);
  if (c === 8) reage("alegre", 1600);
});
$$(".canal input").forEach(i => { const f = () => { i.style.setProperty("--v", i.value + "%"); i.nextElementSibling.textContent = +i.value ? i.value + "%" : "mudo"; }; i.addEventListener("input", f); f(); });
$$(".saida button").forEach(b => b.addEventListener("click", () => $$(".saida button").forEach(o => o.setAttribute("aria-pressed", o === b))));

const icone = d => `<svg class="ico" viewBox="0 0 24 24" aria-hidden="true"><path d="${d}"/></svg>`;
const AVISOS = [
  ["Agenda", "Reunião de equipe", "Começa às 14:30.", "#c08cff", "M8 2v4M16 2v4M3 10h18M5 4h14a2 2 0 0 1 2 2v14a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V6a2 2 0 0 1 2-2Z"],
  ["Bateria", "Bateria baixa", "20% restantes", "#ff7a6e", "M4 7h12a2 2 0 0 1 2 2v6a2 2 0 0 1-2 2H4a2 2 0 0 1-2-2V9a2 2 0 0 1 2-2ZM22 11v2M6 11v2"],
  ["Downloads", "Novo download", "Orçamento.xlsx", "", "M12 3v12M7 10l5 5 5-5M4 21h16"],
  ["Água", "Hora de beber água", "3 de 8 copos hoje", "#8fe4ff", "M12 3s7 7.2 7 12a7 7 0 0 1-14 0c0-4.8 7-12 7-12Z"]
];
let qualAviso = -1, trocaAviso = 0;
function aviso(a) {
  const p = paineis.aviso;
  $("small", p).textContent = a[0]; $("b", p).textContent = a[1]; $("p", p).textContent = a[2]; $(".selo", p).innerHTML = icone(a[4]);
  ilha.style.setProperty("--cor-aviso", a[3] || "var(--acento)");
}
aviso(AVISOS[0]);

/* Letra */
const versos = $$(".letra p"), LETRA = 2.9; let faixa = 0;
function letra(t) {
  const n = Math.floor(t / LETRA) % versos.length;
  versos.forEach((v, i) => { v.style.setProperty("--n", n); v.classList.toggle("on", i === n); });
  const s = 42 + Math.floor(t) % 150;
  $(".tempo time").textContent = `${Math.floor(s / 60)}:${String(s % 60).padStart(2, "0")}`;
  $(".tempo i").style.setProperty("--v", s / 198);
}

/* ---------- Orb: os pedidos ---------- */
const estadoOrb = $(".orb .estado"), falaOrb = $(".orb .fala"), brilho = $("#brilho");
let voz = 0, pedidoVivo = 0, ocupado = 0;
const espera = ms => new Promise(r => setTimeout(r, ms));
function reage(pose, ms) { olhosIlha.pose = olhosOrb.pose = pose; acorda(); clearTimeout(reage.t); if (ms) reage.t = setTimeout(() => { olhosIlha.pose = olhosOrb.pose = "aberto"; }, ms); }
const FEITOS = {
  video: [["Vídeo pausado", "Primeiro pedido feito, vamos ao segundo"], ["Spotify aberto", "Os dois pedidos, na ordem"]],
  oi: [["Enviada para Marina Costa", "Mensagem: Oi"]],
  brilho: [["Brilho em 35%", "Tela interna"]],
  timer: [["Timer de 10 minutos", "Contando no topo da tela"]],
  sair: [["Até mais", ""]]
};
async function pede(botao) {
  const id = ++pedidoVivo, qual = botao.dataset.pedido, frase = botao.textContent, vivo = () => id === pedidoVivo;
  $$(".pedidos button").forEach(b => b.setAttribute("aria-pressed", b === botao));
  ocupado = 1; brilho.style.opacity = 0; segura = 0;
  vai("orb"); reage("arregalado"); estadoOrb.textContent = "Ouvindo…"; voz = 1;
  if (calmo.matches) falaOrb.textContent = frase;
  else { const ps = frase.split(" "); for (let i = 1; i <= ps.length; i++) { falaOrb.textContent = ps.slice(0, i).join(" "); await espera(170); if (!vivo()) return; } }
  voz = .25; reage("aberto"); await espera(520); if (!vivo()) return;
  for (const [t, s] of FEITOS[qual]) {
    estadoOrb.textContent = t; falaOrb.textContent = s; reage(qual === "oi" ? "alegre" : "risada", 1500); voz = 0;
    if (qual === "brilho") brilho.style.opacity = .55;
    if (qual === "timer") { await espera(1300); if (!vivo()) return; foco = 600; pinta(foco); conta.textContent = "10:00"; vai("foco"); }
    await espera(qual === "sair" ? 700 : 1700); if (!vivo()) return;
  }
  if (qual === "brilho") { await espera(700); if (!vivo()) return; brilho.style.opacity = 0; }
  if (qual === "sair") vai("pilula");
  botao.setAttribute("aria-pressed", "false"); ocupado = 0;
  if (qual !== "sair") { await espera(1600); if (!vivo()) return; if (atual?.dataset.painel === "orb") { foco = 1500; vai("orb"); } }
  estadoOrb.textContent = "Quer mais algo?"; falaOrb.textContent = "Escolha outro pedido aqui embaixo.";
}
function largaOrb() { pedidoVivo++; ocupado = 0; voz = 0; brilho.style.opacity = 0; $$(".pedidos button").forEach(b => b.setAttribute("aria-pressed", "false")); estadoOrb.textContent = "Pode falar"; falaOrb.textContent = "Escolha um pedido aqui embaixo."; }
$$(".pedidos button").forEach(b => { b.setAttribute("aria-pressed", "false"); b.addEventListener("click", () => pede(b)); });

/* ---------- Abrir com o mouse, toque ou teclado ---------- */
let segura = 0, fecha = 0;
const daHora = () => atual?.dataset.painel || "pilula";
function abre(ms) { segura = 1; clearTimeout(fecha); vai("inicio"); if (ms) fecha = setTimeout(recolhe, ms); }
function recolhe() { segura = 0; if (!ocupado && !baixando) vai(daHora()); }
casco.addEventListener("pointerenter", e => { clearTimeout(fecha); if (e.pointerType === "mouse" && estado === "pilula") abre(); });
casco.addEventListener("pointerleave", e => { if (e.pointerType === "mouse" && segura) { clearTimeout(fecha); fecha = setTimeout(recolhe, 380); } });
paineis.pilula.addEventListener("click", () => { abre(4200); });
$("#experimente").addEventListener("click", () => estado === "pilula" ? abre(4200) : recolhe());
addEventListener("keydown", e => { if (e.key === "Escape" && segura) recolhe(); });

/* ---------- Baixar: o link já é o instalador; a ilha só conta o que vem depois ---------- */
let baixando = 0;
$$("[data-baixar]").forEach(a => a.addEventListener("click", () => {
  baixando = 1; clearTimeout(fecha);
  aviso(["Download", "O instalador está vindo", "Quando terminar, abra o arquivo", "", AVISOS[2][4]]);
  vai("aviso"); reage("alegre", 2500);
  $("#depois").innerHTML = "Abra o <span translate=\"no\">TzIsland-win-Setup.exe</span> quando o download terminar. Se o Windows avisar, clique em Mais informações e em Executar assim mesmo.";
  setTimeout(() => { baixando = 0; qualAviso = -1; vai(daHora()); setTimeout(() => aviso(AVISOS[0]), 400); }, 6500);
}));

/* No celular não dá para instalar: o link vai para o PC. */
if (/Android|iPhone|iPad/i.test(navigator.userAgent)) {
  const m = $("#mandar"), link = $("link[rel=canonical]").href;
  m.hidden = false; $("#experimente").hidden = true;
  m.addEventListener("click", async () => {
    try {
      if (navigator.share) await navigator.share({ title: "OrbiTz para Windows", url: link });
      else { await navigator.clipboard.writeText(link); m.textContent = "Link copiado"; }
    } catch (e) { if (e.name !== "AbortError") m.textContent = link; }
  });
}

/* ---------- Telas do app ---------- */
const abas = $$("[role=tab]"), tela = $("#tela");
function mostra(aba, foca) {
  if (aba.getAttribute("aria-selected") === "true") return;
  abas.forEach(a => { const s = a === aba; a.setAttribute("aria-selected", s); a.tabIndex = s ? 0 : -1; });
  if (foca) aba.focus({ preventScroll: true });
  if (innerWidth <= 860) aba.parentElement.scrollTo({ left: aba.offsetLeft - 20, behavior: calmo.matches ? "auto" : "smooth" });
  tela.setAttribute("aria-labelledby", aba.id);
  const nome = aba.id.slice(2), nova = new Image(1786, nome === "orb" ? 750 : 600), velhas = $$("img", tela);
  nova.alt = aba.dataset.alt; nova.src = `img/${nome}.webp`;
  nova.decode().catch(() => {}).then(() => {
    if (aba.getAttribute("aria-selected") !== "true") return;
    tela.append(nova);
    // Só a que entra fica; a de antes encolhe para a pílula enquanto a nova se abre dela.
    const fim = velhas.map(v => v.animate(calmo.matches ? [{ opacity: 1 }, { opacity: 0 }] : [{ opacity: 1 }, { opacity: 0, transform: "scale(.94)", filter: "blur(8px)" }], { duration: 180, fill: "forwards", easing: "ease-out" }).finished);
    if (!calmo.matches) nova.animate([{ opacity: 0, transform: "scale(.9)", clipPath: "inset(0 38% 78% 38% round 40px)" }, { opacity: 1, transform: "none", clipPath: "inset(-10% -10% -14% -10% round 40px)" }], { duration: 620, easing: "cubic-bezier(.2,1.12,.36,1)" });
    Promise.all(fim).then(() => velhas.forEach(v => v.remove()));
  });
}
abas.forEach((a, i) => {
  a.addEventListener("click", () => mostra(a));
  a.addEventListener("keydown", e => {
    const n = { ArrowDown: i + 1, ArrowRight: i + 1, ArrowUp: i - 1, ArrowLeft: i - 1, Home: 0, End: abas.length - 1 }[e.key];
    if (n === undefined) return;
    e.preventDefault(); mostra(abas[(n + abas.length) % abas.length], true);
  });
});

/* ---------- Cor e estilo ---------- */
let acento = [165, 245, 43];
const rgb = h => [1, 3, 5].map(i => parseInt(h.slice(i, i + 2), 16));
$$("input[name=cor]").forEach(r => r.addEventListener("change", () => { raiz.style.setProperty("--acento", r.value); acento = rgb(r.value); reage("alegre", 1100); }));
$$("input[name=estilo]").forEach(r => r.addEventListener("change", () => { ilha.classList.toggle("classico", r.value === "classico"); ilha.classList.toggle("flutuante", r.value !== "classico"); }));

/* ---------- O relógio da página ---------- */
const partes = $$("section[data-hora]");
let atual = null, hora = 8, horaVista = 8, marcos = [];
function mapeia() { marcos = partes.map(s => ({ y: s.offsetTop, h: +s.dataset.hora, s })); }
function rola() {
  const y = scrollY, H = innerHeight, fim = document.body.scrollHeight - H;
  let i = marcos.length - 1; while (i > 0 && marcos[i].y > y) i--;
  const a = marcos[i], b = marcos[i + 1];
  // O tempo para enquanto a pessoa lê e corre na passagem de uma parte para a outra.
  if (b) { const t = clamp((y - a.y) / (b.y - a.y)); hora = lerp(a.h, b.h, suave(.42, 1, t)); }
  else hora = Math.max(a.h, 30.4 + clamp((y - a.y) / Math.max(1, fim - a.y)));
  if (!b && y >= a.y) hora = Math.max(hora, a.h);
  let nova = partes[0]; for (const m of marcos) if (m.y < y + H * .55) nova = m.s;
  if (nova !== atual) {
    const saiu = atual; atual = nova;
    if (saiu?.dataset.painel === "orb") largaOrb();
    if (nova.dataset.painel === "foco") foco = 1500;
    if (nova.dataset.painel === "media") { faixa = LETRA; letra(faixa); }
    raiz.classList.toggle("corre", nova.matches(".telas,.cores,.duvidas,.fim"));
    if (!segura && !baixando) vai(daHora());
  }
  acorda();
}

/* ---------- Céu ---------- */
const hex = s => s.split(" ").map(c => rgb("#" + c).map(v => v / 255)).flat();
const CEU = [ // hora, alto, horizonte, serra de longe, serra de perto
  [6, "8fa8e8 ffd3b8 c9a7c9 8e86be"], [8, "7fb8f5 ffe3c7 a9c4e6 6f9bd1"], [11, "5fadf3 d9f1ff 9ccbee 5c9fdb"], [15, "74b6ee fff0cc a8cfe2 6fa6c4"],
  [16.9, "98a5e6 ffcf9c e2a9a6 b288b8"], [17.6, "5d4ea2 fb8c66 a04a80 4a2768"], [18.1, "45318a 9c3d56 74306b 371d54"], [18.8, "2f226a 964060 602a66 2a174a"], [20.2, "14153c 523890 2b2160 15113a"], [22, "080c24 1c2d62 111c46 0a102c"],
  [26, "050817 122048 0d1638 070c22"], [28.6, "141a42 5c4a8c 2f2b62 191a42"], [29.7, "6f7cc4 f5a99a a583b4 6f68a6"], [31, "8fb4f0 ffdcc0 c6b0d6 8f97cf"]
].map(([h, c]) => [h, hex(c)]);
const cor = new Float32Array(12);
function paleta(h) {
  let i = 0; while (i < CEU.length - 2 && CEU[i + 1][0] < h) i++;
  const [a, ca] = CEU[i], [b, cb] = CEU[i + 1], t = clamp((h - a) / (b - a));
  for (let n = 0; n < 12; n++) cor[n] = lerp(ca[n], cb[n], t);
}
const ceu = $("#ceu"), gl = ceu.getContext("webgl", { alpha: false, antialias: false, powerPreference: "low-power", failIfMajorPerformanceCaveat: true });
const FRAG = `precision highp float;
uniform vec2 R;uniform float T,H,N,M,V,D;uniform vec3 C[4],A;uniform vec3 S;
float h1(vec2 p){p=fract(p*vec2(123.34,456.21));p+=dot(p,p+45.32);return fract(p.x*p.y);}
float n2(vec2 p){vec2 i=floor(p),f=fract(p);f=f*f*(3.-2.*f);return mix(mix(h1(i),h1(i+vec2(1,0)),f.x),mix(h1(i+vec2(0,1)),h1(i+vec2(1,1)),f.x),f.y);}
float morro(float x,float c,float w,float a){float d=(x-c)/w;float b=max(0.,1.-d*d);return a*b*sqrt(b)*(.62+.3*n2(vec2(x*8.+c*7.,c))+.14*n2(vec2(x*23.,c*3.)));}
float ilhas(float x){return max(max(morro(x,.42,.46,.06),morro(x,.66,.22,.125)),max(max(morro(x,2.6,.5,.045),morro(x,3.45,.3,.115)),max(morro(x,3.85,.55,.06),morro(x,5.3,.5,.1))));}
void main(){
 vec2 u=gl_FragCoord.xy/R;float asp=R.x/R.y;vec2 p=vec2(u.x*asp,u.y);
 float y=clamp((u.y-.30)/.70,0.,1.);
 vec3 c=mix(C[1],C[0],pow(y,.62));
 // nuvens compridas e lentas; de noite quase somem
 float nv=n2(vec2(p.x*1.1+T*.012,p.y*4.2-T*.004)+n2(p*2.3+T*.01)*.8);
 c=mix(c,mix(C[1],vec3(1),.35*(1.-N)),smoothstep(.52,.95,nv)*(.42-.32*N)*smoothstep(1.,.35,u.y));
 // estrelas
 if(N>.01){
  vec2 gp=gl_FragCoord.xy/(R.y/46.),g=floor(gp);float e=fract(sin(dot(g,vec2(41.73,289.17)))*43758.5453),e2=fract(e*917.3),e3=fract(e*373.7);
  float ds=length(gp-g-vec2(.15+.7*e2,.15+.7*e3)),tam=.028+.05*e*e*e;
  c+=N*step(.62,e)*smoothstep(tam,tam*.3,ds)*(.35+.65*e2)*(.75+.25*sin(T*(.6+e3)+e*90.))*smoothstep(.36,.62,u.y);
 }
 // sol: brilho e disco
 vec2 q=p-vec2(S.x*asp,S.y);float d=length(q),r=S.z;
 vec3 sol=mix(vec3(1.,.985,.93),vec3(1.,.80,.52),V);
 c=1.-(1.-c)*(1.-sol*clamp(exp(-d*d/(r*r*4.))*.55+exp(-d/(r*3.4))*.34,0.,1.)*(1.-M)*(1.-N*.9));
 c=mix(c,sol,smoothstep(r,r-.0045,d)*(1.-M)*(1.-N));
 // o Orb: a mesma bola, agora de luz corrente (as cores do app)
 if(M>.001&&d<r*3.2){
  float f=T*(.45+D);vec2 k=q/r;
  float z=sqrt(max(0.,1.-dot(k,k)));vec2 w=k*(1.35-.45*z);
  float a1=n2(w*1.5+vec2(f*.5,-f*.32)),a2=n2(w*1.9-vec2(f*.36,f*.41)+7.3),a3=n2(w*1.3+vec2(-f*.28,f*.37)+3.1);
  vec3 o=vec3(.018,.022,.05);
  o+=A*smoothstep(.42,.95,a1)*1.15+vec3(.28,.62,.95)*smoothstep(.45,.98,a2)*.85+vec3(.62,.34,.95)*smoothstep(.45,.98,a3)*.9;
  o*=.45+.65*z;o+=pow(1.-z,3.2)*mix(A,vec3(.55,.8,1.),.5)*.9;
  o+=vec3(1)*pow(max(0.,1.-length(k-vec2(-.36,.46))*1.9),3.)*.3;
  c+=mix(A,vec3(.55,.45,1.),.45)*(exp(-max(0.,d-r)/(r*.42))*.5)*M;
  c=mix(c,o,smoothstep(r,r-.004,d)*M);
  // coroa de traços, que cresce com a voz
  float an=atan(q.y,q.x)*30./3.14159,di=abs(fract(an)-.5);
  float al=.03+.05*D*n2(vec2(floor(an)*.7,T*7.));
  float on=smoothstep(.3,.2,di)*smoothstep(0.,.004,d-r*1.13)*smoothstep(.004,0.,d-r*(1.13+al*2.2));
  c=mix(c,mix(A,vec3(.65,.75,1.),.35),on*M*.85);
 }
 // ilhas ao longe
 float hz=.33,x=p.x+H;
 float t=ilhas(x)-(u.y-hz);
 vec3 terra=mix(C[2],C[3],.55);
 if(u.y>=hz)c=mix(c,mix(terra,C[1],.5*smoothstep(.05,0.,u.y-hz)),smoothstep(-.0012,.0022,t));
 else{
  // mar: ondas em perspectiva, que somem perto do horizonte para não cintilar
  float k=(hz-u.y)/hz,z=1./(k*.9+.045);
  vec2 w=vec2((p.x-.5*asp)*z*1.5+H*3.,z*5.5+T*.32);
  float o1=n2(w+vec2(T*.12,0.)),o2=n2(w*vec2(1.9,2.6)-vec2(T*.17,T*.22)),o3=n2(w*vec2(4.6,6.)+vec2(T*.3,0.));
  float onda=(o1*.5+o2*.32+o3*.18-.5)*smoothstep(0.,.16,k);
  vec3 mar=mix(mix(C[1],C[2],.55),C[3],pow(clamp(k*1.15,0.,1.),.55));
  mar=mix(mar,mix(C[2],C[1],.6),smoothstep(.02,.34,onda)*.5*(1.-.5*k));
  mar=mix(mar,mar*.86,smoothstep(.0,-.3,onda)*.8);
  // reflexo das ilhas
  mar=mix(mar,terra,.42*smoothstep(-.004,.012,ilhas(x+onda*.05)*.8-(hz-u.y)));
  // caminho de luz do sol ou do Orb
  float dx=(p.x-S.x*asp)/(r*(.55+2.1*k)),fx=exp(-dx*dx);
  float br=smoothstep(.10-.22*fx,.34,onda+.10*(1.-k))*fx;
  float alto=smoothstep(hz-.1,hz+.06,S.y);
  vec3 lu=mix(sol,mix(A,vec3(.55,.6,1.),.45+.45*sin(T*.7+k*7.)),M);
  mar=mix(mar,lu,br*alto*mix(.8*(1.-N),.34*smoothstep(.34,.02,k),M));
  mar+=lu*fx*.10*alto*max(M*.4*smoothstep(.6,0.,k),1.-max(N,M));
  c=mix(mar,C[1],.75*smoothstep(.05,0.,k));
 }
 c+=(h1(gl_FragCoord.xy+fract(T)*61.)-.5)*.022;
 gl_FragColor=vec4(c,1);
}`;
let U = null;
function monta() {
  if (!gl) return;
  // Desenho por software (sem placa de vídeo): vale mais a página leve, com o céu em CSS.
  const info = gl.getExtension("WEBGL_debug_renderer_info");
  if (info && /swiftshader|llvmpipe|basic render/i.test(gl.getParameter(info.UNMASKED_RENDERER_WEBGL))) return;
  const sh = (t, s) => { const o = gl.createShader(t); gl.shaderSource(o, s); gl.compileShader(o); return o; };
  const p = gl.createProgram();
  gl.attachShader(p, sh(gl.VERTEX_SHADER, "attribute vec2 a;void main(){gl_Position=vec4(a,0,1);}"));
  gl.attachShader(p, sh(gl.FRAGMENT_SHADER, FRAG)); gl.linkProgram(p);
  if (!gl.getProgramParameter(p, gl.LINK_STATUS)) { console.warn("céu:", gl.getProgramInfoLog(p)); return; }
  gl.useProgram(p);
  gl.bindBuffer(gl.ARRAY_BUFFER, gl.createBuffer()); gl.bufferData(gl.ARRAY_BUFFER, new Float32Array([-1, -1, 3, -1, -1, 3]), gl.STATIC_DRAW);
  gl.enableVertexAttribArray(0); gl.bindAttribLocation(p, 0, "a"); gl.vertexAttribPointer(gl.getAttribLocation(p, "a"), 2, gl.FLOAT, false, 0, 0);
  U = Object.fromEntries(["R", "T", "H", "N", "M", "V", "D", "C", "A", "S"].map(n => [n, gl.getUniformLocation(p, n)]));
}
let nitidez = Math.min(devicePixelRatio || 1, 1.25);
function telaCheia() { ceu.width = Math.round(innerWidth * nitidez); ceu.height = Math.round(innerHeight * nitidez); gl?.viewport(0, 0, ceu.width, ceu.height); }
ceu.addEventListener("webglcontextlost", e => { e.preventDefault(); U = null; });
ceu.addEventListener("webglcontextrestored", () => { monta(); acorda(); });

let ceuEm = -9, fundoEm = "", tempo = 20, vozVista = 0, ehNoite = null;
const caixaOrb = $("#orb-olhos"), horas = $$(".hora"), tema = $("meta[name=theme-color]");
function desenhaCeu(h) {
  paleta(h);
  const noite = suave(18.2, 20.4, h) * (1 - suave(28.6, 29.9, h)), orb = suave(17.35, 17.95, h) * (1 - suave(18.9, 19.9, h));
  const L = innerWidth / innerHeight, estreito = L < .8;
  // O sol nasce à esquerda e se põe no meio, onde vira o Orb; o da manhã seguinte nasce outra vez à esquerda.
  const m = suave(6, 17.7, h), madruga = h > 27;
  let sx = madruga ? lerp(.7, .76, suave(29, 31.4, h)) : lerp(estreito ? .2 : .14, .8, m), sy = madruga ? lerp(.1, .5, suave(29, 31.4, h)) : .47 + .36 * Math.sin(Math.PI * clamp((h - 5.2) / 13));
  const junta = suave(16.4, 17.9, h) * (madruga ? 0 : 1);
  sx = lerp(sx, .5, junta); sy = lerp(sy, estreito ? .645 : .59, junta);
  sy -= suave(18.9, 20, h) * .6 * (madruga ? 0 : 1);
  const r = lerp(estreito ? .05 : .058, estreito ? .072 : .115, orb);
  if (U) {
    gl.uniform2f(U.R, ceu.width, ceu.height); gl.uniform1f(U.T, tempo); gl.uniform1f(U.H, h * .16); gl.uniform1f(U.N, noite); gl.uniform1f(U.M, orb);
    gl.uniform1f(U.V, madruga ? .55 : suave(15, 17.6, h)); gl.uniform1f(U.D, vozVista); gl.uniform3fv(U.C, cor); gl.uniform3f(U.A, acento[0] / 255, acento[1] / 255, acento[2] / 255); gl.uniform3f(U.S, sx, sy, r);
    gl.drawArrays(gl.TRIANGLES, 0, 3);
  } else if (Math.abs(h - ceuEm) > .03 || h === hora) {
    ceuEm = h;
    const c = i => `rgb(${[0, 1, 2].map(k => Math.round(cor[i * 3 + k] * 255)).join(" ")})`;
    const fundo = `linear-gradient(${c(0)},${c(1)} 67%,${c(2)} 67%,${c(3)}) fixed`;
    if (fundo !== fundoEm) raiz.style.background = fundoEm = fundo;
  }
  const lado = r * innerHeight * 1.62;
  caixaOrb.style.opacity = suave(.75, 1, orb); caixaOrb.classList.toggle("bola", !U);
  caixaOrb.style.transform = `translate(${sx * innerWidth - 50}px,${(1 - sy) * innerHeight - 26}px) scale(${lado / 100})`;
  const n = h > 17.5 && h < 29.45;
  if (n !== ehNoite) { ehNoite = n; raiz.classList.toggle("noite", n); }
  return orb;
}
let horaEscrita = "";
function escreveHora(h) {
  const min = Math.round((h % 24) * 60 / 5) * 5, t = `${String(Math.floor(min / 60) % 24).padStart(2, "0")}:${String(min % 60).padStart(2, "0")}`;
  if (t === horaEscrita) return;
  horaEscrita = t; cartoes(h); horas.forEach(e => e.textContent = t);
  tema.content = "#" + [0, 1, 2].map(i => Math.round(cor[i] * 255).toString(16).padStart(2, "0")).join("");
}

/* ---------- Um relógio só para tudo ---------- */
let pedido = 0, antes = 0, quieto = 0, lento = 0, medidos = 0, fracas = 0;
function acorda() { quieto = 0; if (!pedido && !document.hidden) { antes = 0; pedido = requestAnimationFrame(quadro); } }
let desenhou = 0;
function quadro(agoraMs) {
  pedido = 0;
  const passou = antes ? (agoraMs - antes) / 1000 : .016, dt = Math.min(.05, passou); antes = agoraMs;
  const mexe = molas(dt), dif = hora - horaVista;
  horaVista = calmo.matches || Math.abs(dif) < .0015 ? hora : horaVista + dif * (1 - Math.exp(-dt * 9));
  const andando = horaVista !== hora || mexe;
  if (!calmo.matches) {
    olhosIlha.passo(dt);
    vozVista = lerp(vozVista, voz, 1 - Math.exp(-dt * 7));
    if (estado === "orb") barras.forEach((b, i) => { const c = i < 11 ? i : 21 - i, o = .1 + (.12 + .78 * vozVista) * Math.abs(Math.sin(agoraMs / 1000 * (5 + i % 4) + i * 1.7)) * (.35 + c / 15); b.style.setProperty("--a", o.toFixed(3)); });
    if (estado === "media") { const a = Math.floor(faixa * 2); faixa += dt; if (Math.floor(faixa * 2) !== a) letra(faixa); }
    if (estado === "foco") { const a = Math.ceil(foco); foco = Math.max(0, foco - dt); const s = Math.ceil(foco); if (s !== a) { conta.textContent = `${String(Math.floor(s / 60)).padStart(2, "0")}:${String(s % 60).padStart(2, "0")}`; pinta(s); } }
    if (estado === "aviso" && !baixando && (trocaAviso += dt) > 3.4) { trocaAviso = 0; proximoAviso(); }
    tempo += dt;
  }
  // O céu parado anda a 30 quadros; com a rolagem ou o Orb, a todos.
  const orbVivo = horaVista > 17.3 && horaVista < 19.9;
  if (andando || orbVivo || agoraMs - desenhou > 32) {
    desenhou = agoraMs; const orb = desenhaCeu(horaVista); escreveHora(horaVista);
    if (orb > 0 && !calmo.matches) olhosOrb.passo(Math.max(dt, .016));
  }
  // Máquina fraca: menos pontos no céu e, se ainda não der, o céu desenhado só com CSS.
  if (U && passou < .8) { lento += passou > .024 ? 1 : 0; if (++medidos === 45) { fracas = lento > 22 ? fracas + 1 : 0; if (fracas > 1) { fracas = 0; if (nitidez > .5) { nitidez *= .65; telaCheia(); } else { U = null; ceu.width = ceu.height = 1; ceu.style.visibility = "hidden"; } } lento = medidos = 0; } }
  if (!calmo.matches || andando) pedido = requestAnimationFrame(quadro);
}
async function proximoAviso() {
  const p = paineis.aviso; qualAviso = (qualAviso + 1) % AVISOS.length;
  p.classList.remove("vivo"); forma.w.a *= .93; acorda(); await espera(210);
  if (estado !== "aviso" || baixando) return;
  aviso(AVISOS[(qualAviso + 1) % AVISOS.length]); p.classList.add("vivo"); alvo();
}

/* ---------- Partida ---------- */
monta(); if (!U) ceu.style.visibility = "hidden"; telaCheia(); mede(); mapeia(); letra(0); rola(); horaVista = hora;
desenhaCeu(hora); escreveHora(hora);
addEventListener("scroll", rola, { passive: true });
addEventListener("resize", () => { telaCheia(); mede(); mapeia(); rola(); });
document.addEventListener("visibilitychange", () => { if (document.hidden) { cancelAnimationFrame(pedido); pedido = 0; } else acorda(); });
calmo.addEventListener("change", acorda);
document.fonts?.ready.then(() => { mapeia(); rola(); });
new ResizeObserver(() => { mapeia(); }).observe($("main"));
// A placa de vídeo prepara cada efeito na primeira vez que o vê, e isso trava um instante.
// Os painéis aparecem quase transparentes logo no começo, para a rolagem já encontrar tudo pronto.
function aquece(estados, i = 0) {
  if (i === estados.length) { ilha.classList.remove("aquece"); ilha.dataset.estado = estado; return; }
  ilha.dataset.estado = estados[i];
  setTimeout(() => aquece(estados, i + 1), 60);
}
if (scrollY < 40) { ilha.classList.add("aquece"); aquece(["aviso", "orb", "media", "inicio"]); }
// A chegada: ela se abre uma vez, sozinha, e volta a ser pequena.
if (scrollY < 40) setTimeout(() => { if (estado === "pilula" && scrollY < 200) abre(3000); }, calmo.matches ? 0 : 900);
})();
