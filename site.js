// TzOrbity: a página é um filme de um dia. A rolagem é o tempo: ela move o relógio, o céu, as letras no mar e a ilha.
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
  marra: [28.4,-7, 20,-1.2, 10.5,2.6, 2.4,5.6, 5.4,7.4, 9.6,8.2, 14,8, 21,7.6, 25.8,1.4],
  fechado: [26.8,-1.6, 20.5,1.9, 11,4, 3,4.6, 6.5,5, 10.5,5.2, 14,4.9, 19.5,4.3, 23.8,2],
  arregalado: [28,-11.5, 18.5,-8.6, 8.5,-2.2, 2.4,4.6, 4.6,8.4, 9,11, 14,11, 22.5,11, 26.6,3],
  risada: [27.4,-7.2, 19.5,-3.8, 10.5,.4, 2.6,6, 7.4,4, 11.8,2.1, 16.6,2.1, 22,2.1, 26.4,3.8],
  alegre: [27.4,.6, 23.4,-13.2, 9,-12.2, 2.8,4.8, 6.6,-.6, 10.6,-2.6, 15,-2.6, 20,-2.6, 24.2,-1.6]
};
class Olhos {
  constructor(svg) { this.p = $$("path", svg); this.v = POSES.aberto.slice(); this.pose = "aberto"; this.pisca = 2; this.t = 0; this.desenha(1); }
  passo(dt) {
    this.t += dt;
    const alvo = POSES[this.pose], k = 1 - Math.exp(-dt * 9);
    for (let i = 0; i < 18; i++) this.v[i] = lerp(this.v[i], alvo[i], k);
    this.pisca -= dt;
    if (this.pisca < -.3) this.pisca = 3 + Math.random() * 4;
    this.desenha(this.pisca < 0 ? 1 - .96 * Math.sin(-this.pisca / .3 * Math.PI) ** 2 : 1);
  }
  desenha(abre) {
    const f = POSES.fechado, q = this.v.map((x, i) => lerp(f[i], x, clamp(abre)));
    [-1, 1].forEach((lado, n) => {
      const c = i => (q[i * 2] * lado).toFixed(2) + " " + q[i * 2 + 1].toFixed(2);
      this.p[n].setAttribute("d", `M${c(0)}C${c(1)} ${c(2)} ${c(3)}C${c(4)} ${c(5)} ${c(6)}C${c(7)} ${c(8)} ${c(0)}Z`);
    });
  }
}

/* ---------- Tela ----------
   No celular a barra do navegador some e volta com a rolagem. O cenário usa a altura maior (lvh) e o texto a menor
   (svh), que não mudam: nada pula. */
const regua = document.createElement("i"), vis = { L: 0, A: 0, S: 0, pe: false, justa: false, Z: .36, zc: {} };
regua.style.cssText = "position:fixed;top:0;left:0;width:0;visibility:hidden;pointer-events:none"; document.body.append(regua);
function medeTela() {
  const alt = u => { regua.style.height = "100" + u; return regua.offsetHeight || innerHeight; }, toque = matchMedia("(pointer:coarse)").matches;
  const L = innerWidth, A = toque ? alt("lvh") : innerHeight, S = toque ? alt("svh") : innerHeight;
  if (L === vis.L && A === vis.A && S === vis.S) return false;
  Object.assign(vis, { L, A, S, pe: L / A < .8, justa: L / A < .8 || S < 560 }); return true;
}
medeTela();

/* ---------- Ilha: molas do estilo "Fluida" (Core/AnimProfiles.cs) ---------- */
const ilha = $("#ilha"), casco = $(".casco"), paineis = Object.fromEntries($$(".painel").map(p => [p.dataset.painel, p]));
const mola = (v, k, c) => ({ v, a: v, s: 0, k, c });
const forma = { w: mola(178, 320, 28), h: mola(36, 250, 25), r: mola(18, 260, 26), y: mola(14, 170, 19) };
const RAIO = { pilula: 18, aviso: 43, orb: 40 };
let estado = "", escala = 1, lugar = { y: 14, z: 1 };
function mede() {
  escala = innerWidth <= 640 ? Math.min(1.12, (innerWidth - 16) / 356) : vis.justa ? Math.min(1, vis.S * .45 / 200) : clamp(Math.min(innerWidth / 1180, innerHeight / 760), .86, 1.24);
  if (estado) alvo();
}
function alvo() {
  const p = paineis[estado], perto = lugar.y < 90 && innerWidth > 640;
  const cabe = (perto ? innerWidth - 370 : innerWidth - 16) / p.offsetWidth;
  const k = Math.min((estado === "pilula" ? (innerWidth < 345 ? .74 : innerWidth < 385 ? .88 : 1) : escala) * lugar.z, cabe);
  ilha.style.setProperty("--k", k.toFixed(3));
  forma.w.a = p.offsetWidth * k; forma.h.a = p.offsetHeight * k; forma.r.a = (RAIO[estado] || 34) * k;
  forma.y.a = ilha.classList.contains("classico") && lugar.y < 60 ? 0 : lugar.y;
  if (calmo.matches) for (const m of Object.values(forma)) { m.v = m.a; m.s = 0; }
  veste(); acorda();
}
function fica(y, z) { if (y !== lugar.y || z !== lugar.z) { lugar = { y, z }; alvo(); } }
function vai(novo) {
  if (novo === estado) return;
  const abre = estado === "pilula";
  estado = novo; ilha.dataset.estado = novo; vesteFones();
  for (const [nome, p] of Object.entries(paineis)) { const v = nome === novo; p.classList.toggle("vivo", v); p.inert = !v; }
  // Recolher é mais firme que abrir, como no app.
  [forma.w.k, forma.w.c] = abre || novo !== "pilula" ? [320, 28] : [340, 30];
  [forma.h.k, forma.h.c] = abre || novo !== "pilula" ? [250, 25] : [340, 32];
  alvo();
}
function veste() {
  casco.style.width = forma.w.v.toFixed(2) + "px"; casco.style.height = forma.h.v.toFixed(2) + "px"; casco.style.borderRadius = Math.max(0, forma.r.v).toFixed(2) + "px";
  balanca();
}
// A ilha boia com o mar e, de fone, curte a batida.
function balanca() {
  const curte = ilha.classList.contains("fones") && !calmo.matches, b = tempo * 5.4;
  const g = curte ? Math.sin(b * .5) * 1.5 : Math.sin(tempoMar * .9) * revolto * 1.7, y = curte ? -Math.abs(Math.sin(b * .5)) * 7 : Math.sin(tempoMar * 1.3) * revolto * 7;
  ilha.style.transform = `translate(-50%,${(forma.y.v + y).toFixed(2)}px) rotate(${g.toFixed(3)}deg)`;
  ilha.classList.toggle("colada", forma.y.v < 1);
}
function molas(dt) {
  let vivo = false;
  for (const m of Object.values(forma)) {
    for (let i = 0; i < 4; i++) { const h = dt / 4; m.s += (m.k * (m.a - m.v) - m.c * m.s) * h; m.v += m.s * h; }
    if (Math.abs(m.a - m.v) > .05 || Math.abs(m.s) > .5) vivo = true; else { m.v = m.a; m.s = 0; }
  }
  if (vivo) veste(); else if (revolto > .01 || fones) balanca();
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
const espectro = $$(".eq i"), nivel = [.3, .3, .3, .3, .3];
$(".agua").addEventListener("click", e => {
  const n = $(".agua i"), c = +n.textContent % 8 + 1; n.textContent = c; e.currentTarget.style.setProperty("--copos", c);
  if (c === 8) reage("alegre", 1600);
});
$$(".canal input").forEach(i => { const f = () => { i.style.setProperty("--v", i.value + "%"); i.nextElementSibling.textContent = +i.value ? i.value + "%" : "mudo"; }; i.addEventListener("input", f); f(); });
const canais = $$(".canal input");
// Quanto o mar sente: o canal mais alto pesa tanto quanto a média.
const som = () => { const v = canais.map(i => +i.value / 100), m = v.reduce((a, b) => a + b) / 4; return Math.pow(clamp((Math.max(...v) * .5 + m * .5 - .12) / .83), 1.5); };
let fones = false;
function saida(b) {
  $$(".saida button").forEach(o => o.setAttribute("aria-pressed", o === b));
  const f = b.textContent === "Fones";
  if (f === fones) return;
  fones = f; vesteFones(); posiciona();
  if (f) setTimeout(() => { if (!fones) return; forma.h.s -= 700; forma.w.s += 700; reage("risada"); agito(.5, .34, 1.6); }, calmo.matches ? 0 : 230);
  else { reage("arregalado", 700); forma.y.s = -500; agito(.5, .34, 2.4); }
}
function vesteFones() { ilha.classList.toggle("fones", fones && cenaViva === "mixer" && estado === "mixer"); }
$$(".saida button").forEach(b => b.addEventListener("click", () => saida(b)));

const icone = d => `<svg class="ico" viewBox="0 0 24 24" aria-hidden="true"><path d="${d}"/></svg>`;
const AVISOS = [
  ["Agenda", "Reunião de equipe", "Começa às 14:30.", "#c08cff", "M8 2v4M16 2v4M3 10h18M5 4h14a2 2 0 0 1 2 2v14a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V6a2 2 0 0 1 2-2Z"],
  ["Bateria", "Bateria baixa", "20% restantes", "#ff7a6e", "M4 7h12a2 2 0 0 1 2 2v6a2 2 0 0 1-2 2H4a2 2 0 0 1-2-2V9a2 2 0 0 1 2-2ZM22 11v2M6 11v2"],
  ["Downloads", "Novo download", "Orçamento.xlsx", "", "M12 3v12M7 10l5 5 5-5M4 21h16"],
  ["Água", "Hora de beber água", "3 de 8 copos hoje", "#8fe4ff", "M12 3s7 7.2 7 12a7 7 0 0 1-14 0c0-4.8 7-12 7-12Z"]
];
function aviso(a) {
  const p = paineis.aviso;
  $("small", p).textContent = a[0]; $("b", p).textContent = a[1]; $("p", p).textContent = a[2]; $(".selo", p).innerHTML = icone(a[4]);
  ilha.style.setProperty("--cor-aviso", a[3] || "var(--acento)");
}
aviso(AVISOS[0]);

/* Letra */
const versos = $$(".letra p"), LETRA = 2.9; let faixa = 0, versoVivo = 0;
function letra(t) {
  const n = Math.floor(t / LETRA) % versos.length;
  versos.forEach((v, i) => { v.style.setProperty("--n", n); v.classList.toggle("on", i === n); });
  const s = 42 + Math.floor(t) % 150;
  $(".tempo time").textContent = `${Math.floor(s / 60)}:${String(s % 60).padStart(2, "0")}`;
  $(".tempo i").style.setProperty("--v", s / 198);
  versoVivo = n;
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
  if (qual !== "sair") { await espera(1600); if (!vivo()) return; if (cenaViva === "orb") { foco = 1500; vai("orb"); } }
  estadoOrb.textContent = "Quer mais algo?"; falaOrb.textContent = "Escolha outro pedido aqui embaixo.";
}
function largaOrb() { pedidoVivo++; ocupado = 0; voz = 0; brilho.style.opacity = 0; $$(".pedidos button").forEach(b => b.setAttribute("aria-pressed", "false")); estadoOrb.textContent = "Pode falar"; falaOrb.textContent = "Escolha um pedido aqui embaixo."; }
$$(".pedidos button").forEach(b => { b.setAttribute("aria-pressed", "false"); b.addEventListener("click", () => pede(b)); });

/* ---------- Abrir com o mouse, toque ou teclado ---------- */
let segura = 0, fecha = 0;
const daHora = () => painelDaCena();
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
  $("#depois").innerHTML = "Abra o <span translate=\"no\">TzOrbity-win-Setup.exe</span> quando o download terminar. Se o Windows avisar, clique em Mais informações e em Executar assim mesmo.";
  setTimeout(() => { baixando = 0; vai(daHora()); }, 6500);
}));

/* No celular não dá para instalar: o link vai para o PC. */
const celular = /Android|iPhone|iPad/i.test(navigator.userAgent);
if (celular) {
  const link = $("link[rel=canonical]").href; $("#experimente").hidden = true; $("#mandar").remove();
  for (const b of $$(".acoes .botao")) {
    const m = document.createElement("button"); m.type = "button"; m.className = "botao"; m.textContent = "Mandar para o meu PC"; b.before(m);
    b.className = "ver baixar"; b.textContent = "Baixar o instalador";
    m.addEventListener("click", async () => {
      try {
        if (navigator.share) await navigator.share({ title: "TzOrbity para Windows", url: link });
        else { await navigator.clipboard.writeText(link); m.textContent = "Link copiado"; }
      } catch (e) { if (e.name !== "AbortError") m.textContent = "Não deu para copiar"; }
    });
  }
}

/* ---------- Letras e enfeites que o JS monta ---------- */
$$("[data-fx]").forEach(h => {
  const t = h.textContent; let n = 0;
  h.innerHTML = `<span class="so-leitor">${t}</span><span aria-hidden="true">` + t.split(" ").map(p => `<span class="p">${[...p].map(l => `<span class="l" style="--i:${n++};--a:${Math.random().toFixed(2)}">${l}</span>`).join("")}</span>`).join(" ") + "</span>";
});
$(".outras").innerHTML = Array.from({ length: 22 }, (_, i) => {
  const a = i * 2.39996, d = 13 + 30 * Math.sqrt((i + .5) / 22);
  return `<i style="--x:${(Math.cos(a) * d).toFixed(1)};--y:${(Math.sin(a) * d * .72).toFixed(1)};--t:${(.75 + (i * 7 % 10) / 14).toFixed(2)};--a:${(i * 13 % 22 / 22).toFixed(2)}"></i>`;
}).join("");
const soltos = $$(".solto").map(e => ({ e, x: +e.style.getPropertyValue("--x"), y: +e.style.getPropertyValue("--y"), r: +e.style.getPropertyValue("--r"), comido: false }));

/* ---------- A roda de telas ---------- */
const anel = $(".anel"), telas = $$(".anel img"), nomes = $$(".nomes button"), legNome = $(".legenda .nome"), legFala = $(".legenda .fala");
let telaViva = -1, rodaCarregou = false;
function carregaRoda() { if (rodaCarregou) return; rodaCarregou = true; telas.forEach(t => {
  // Tamanho certo para cada tela: imagem grande demais, reduzida no giro 3D, sai serrilhada.
  const n = t.dataset.src.replace(".webp", ""); const px = t.offsetWidth * Math.min(devicePixelRatio || 1, 3);
  t.src = n + (px < 800 ? "-720" : px < 1300 ? "-1080" : "") + ".webp";
  // Rede de celular falha: tenta de novo em vez de mostrar imagem quebrada.
  let vezes = 0; const certo = t.src;
  t.addEventListener("error", () => { t.style.visibility = "hidden"; if (vezes++ < 5) setTimeout(() => { t.src = certo + "?" + vezes; }, 900 * vezes); });
  t.addEventListener("load", () => { t.style.visibility = ""; }); t.decode?.().catch(() => {}); }); }
function roda(p) {
  const v = clamp((p - .06) / .86) * (telas.length - 1), base = Math.floor(v), pos = base + suave(.22, .78, v - base), n = Math.round(pos);
  anel.style.setProperty("--g", (-pos * 40).toFixed(2) + "deg");
  telas.forEach((t, i) => t.style.setProperty("--o", clamp(1.15 - Math.abs(i - pos) * .55, .12).toFixed(2)));
  if (n === telaViva) return;
  telaViva = n; legNome.textContent = telas[n].dataset.nome; legFala.textContent = telas[n].dataset.fala;
  nomes.forEach((b, i) => b.setAttribute("aria-current", i === n));
  if (!calmo.matches) { legNome.animate([{ transform: "translateY(.5em) scale(.9)", opacity: 0 }, { transform: "none", opacity: 1 }], { duration: 420, easing: "cubic-bezier(.2,1.6,.4,1)" }); legFala.animate([{ opacity: 0 }, { opacity: 1 }], 420); }
}
nomes.forEach((b, i) => b.addEventListener("click", () => { const m = marcos.find(m => m.nome === "telas"); scrollTo({ top: m.y + (m.fim - m.y) * (.06 + .86 * i / (telas.length - 1)), behavior: calmo.matches ? "auto" : "smooth" }); }));

/* ---------- Cor e estilo ---------- */
let acento = [165, 245, 43], acentoAlvo = acento.slice(), nomeCor = "LIME";
const rgb = h => [1, 3, 5].map(i => parseInt(h.slice(i, i + 2), 16));
$$("input[name=cor]").forEach(r => r.addEventListener("change", () => { raiz.style.setProperty("--acento", r.value); acentoAlvo = rgb(r.value); nomeCor = r.dataset.grande; agito(.5, .3, 1.4); reage("alegre", 1100); acorda(); }));
$$("input[name=estilo]").forEach(r => r.addEventListener("change", () => { ilha.classList.toggle("classico", r.value === "classico"); ilha.classList.toggle("flutuante", r.value !== "classico"); alvo(); }));

/* ---------- As cenas ---------- */
const partes = $$("section[data-hora]");
let hora = 7, horaVista = 7, marcos = [], viva = null, cenaViva = "abre", prog = 0, progReal = 0, bateu = false, engoliu = false;
function mapeia() {
  const max = document.body.scrollHeight - vis.A;
  marcos = partes.map(s => ({ y: s.offsetTop, h: +s.dataset.hora, s, nome: s.dataset.cena, presa: s.classList.contains("cena") }));
  marcos.forEach((m, i) => { m.fim = marcos[i + 1]?.y ?? max; });
  // Tela justa: a linha do mar de cada cena sobe ou desce até o texto dela. O texto fica na água e o céu, livre.
  for (const m of marcos) {
    const c = $(".copia", m.s), padrao = vis.pe ? .4 : .36;
    const mar = vis.justa && c ? clamp(c.offsetTop - (vis.pe ? 20 : 12), vis.A * .3, vis.A * .72) : vis.A * (1 - padrao);
    vis.zc[m.nome] = 1 - mar / vis.A; m.s.style.setProperty("--mar", mar.toFixed(1) + "px");
    if (m.nome === "telas") { const t = $(".titulo", m.s); m.s.style.setProperty("--meio", ((t.offsetTop + t.offsetHeight + c.offsetTop) / 2).toFixed(1) + "px");
      const vao = c.offsetTop - t.offsetTop - t.offsetHeight; $(".roda").style.setProperty("--cabe", (vao / .94).toFixed(0) + "px"); }
  }
}
function painelDaCena() {
  switch (cenaViva) {
    case "ego": return bateu ? "marra" : "pilula";
    case "dia": return engoliu ? "inicio" : "pilula";
    case "foco": case "mixer": case "orb": case "media": return cenaViva;
    case "fim": return vis.justa && vis.S < 690 ? "pilula" : "inicio";   // tela baixa: o espaço é das letras
    default: return "pilula";
  }
}
function lugarDaCena() {
  const H = innerHeight, pe = innerWidth <= 640;
  if (vis.justa) {
    const mar = marDa(cenaViva), meio = (h, z) => [Math.max(vis.pe ? 58 : 10, (mar - h * escala * z) / 2 + 8), z];
    if (cenaViva === "ego") return bateu ? meio(112, vis.pe ? 1.05 : 1) : [-190, 1];
    if (cenaViva === "dia") return engoliu ? meio(paineis.inicio.offsetHeight, 1) : [mar * .54 - 20, vis.pe ? 1.3 : 1.1];
    if (cenaViva === "mixer" && fones) return [pe ? 62 : 30, .84];
    return [vis.pe ? 14 : 8, 1];
  }
  if (cenaViva === "ego") return bateu ? [H * (pe ? .24 : .2), pe ? 1.05 : 1.75] : [-130, 1];
  if (cenaViva === "dia") return engoliu ? [H * (pe ? .16 : .15), pe ? 1 : 1.5] : [H * .44 - 32, pe ? 1.3 : 1.8];
  if (cenaViva === "mixer" && fones) return [pe ? 62 : 74, pe ? .84 : 1];
  if (["foco", "mixer", "media"].includes(cenaViva)) return [pe ? 14 : 22, pe ? 1 : 1.08];
  return [14, 1];
}
const marDa = n => vis.A * (1 - (vis.zc[n] ?? .4));
// Até onde a ilha daquela cena ocupa o alto da tela.
const tetoDa = () => { const p = painelDaCena(); return (vis.pe ? 14 : 8) + paineis[p].offsetHeight * (p === "pilula" ? 1 : escala * (cenaViva === "mixer" && fones ? .84 : 1)) + (cenaViva === "mixer" && fones ? 48 : 0); };
function posiciona() { fica(...lugarDaCena()); }
function rola() {
  const y = scrollY, H = vis.S;
  let i = 0; marcos.forEach((m, n) => { if (y >= m.y - (m.presa && n && marcos[n - 1].presa ? 0 : n ? H * .55 : 0)) i = n; });
  const a = marcos[i], b = marcos[i + 1];
  progReal = clamp((y - a.y) / Math.max(1, a.fim - a.y));
  hora = b ? lerp(a.h, b.h, suave(.5, 1, progReal)) : a.h;
  raiz.classList.toggle("corre", a.nome === "duvidas" || a.nome === "fim" && scrollY < a.y - 8);
  if (a.nome === "duvidas") hora = lerp(a.h, 30, suave(.35, 1, progReal));
  if (a.nome !== cenaViva || !viva) {
    const saiu = cenaViva; cenaViva = a.nome; segura = 0; clearTimeout(fecha); if (viva) { const v = viva; v.classList.remove("on", "bum"); v.classList.add("sai"); clearTimeout(v.fimSaida); v.fimSaida = setTimeout(() => v.classList.remove("sai"), 640); }
    prog = progReal; viva = a.s; viva.classList.remove("sai"); viva.classList.add("on");
    if (saiu === "orb") largaOrb();
    if (saiu === "mixer" && fones) { saida($(".saida button")); reage("aberto"); }
    if (cenaViva === "foco") foco = 1500;
    if (cenaViva === "media") { faixa = 0; letra(0); }
    if (cenaViva === "peso") conta0();
    bateu = false; engoliu = false; soltos.forEach(s => { s.comido = false; s.e.style.opacity = 0; });
    if (["orb", "media", "telas"].includes(cenaViva)) carregaRoda();
    cena();
    if (!segura && !baixando) vai(daHora());
    posiciona();
  }
  acorda();
}
/* O que cada cena faz com o próprio tempo (prog, de 0 a 1). */
function cena() {
  if (cenaViva === "ego") {
    const b = prog > .4;
    if (b !== bateu) {
      bateu = b; viva.classList.toggle("bum", b); if (!segura && !baixando) vai(daHora()); posiciona();
      if (b) { forma.y.s = 2600; reage("marra"); setTimeout(() => { if (bateu) impacto(); }, calmo.matches ? 0 : 110); } else reage("aberto");
    }
  } else if (olhosIlha.pose === "marra") reage("aberto");
  if (cenaViva === "dia") {
    const L = innerWidth / 100, A = vis.justa ? marDa("dia") * .0086 : innerHeight / 100, pe = innerWidth <= 640; let faltam = 0;
    soltos.forEach((s, i) => {
      const q = calmo.matches ? 1 : clamp((prog - .1 - i * .038) / .2), f = q * q * q, chega = calmo.matches ? 1 : 1;
      const giro = (1 - f) * s.r + f * s.r * 9, x = s.x * L * (pe ? .78 : 1) * (1 - f), yy = s.y * A * (1 - f) - Math.sin(q * Math.PI) * 60;
      s.e.style.transform = `translate(-50%,0) translate(${(x + rato.x * s.x * .5).toFixed(1)}px,${Math.max(vis.pe ? 82 - marDa("dia") * .54 : -9999, yy + rato.y * s.y * .5).toFixed(1)}px) rotate(${giro.toFixed(1)}deg) scale(${(1 - f * .85).toFixed(3)})`;
      s.e.style.opacity = q >= 1 ? 0 : chega;
      if (q < 1) faltam++;
      const comido = q >= 1;
      if (comido !== s.comido) { s.comido = comido; if (comido && !calmo.matches) { forma.w.s += 1100; forma.h.s += 420; reage("arregalado", 260); acorda(); } }
    });
    const e = !faltam;
    if (e !== engoliu) { engoliu = e; if (!segura && !baixando) vai(daHora()); posiciona(); if (e) { reage("alegre", 1400); agito(.5, .33, 1.2); } }
  }
  if (cenaViva === "telas") roda(prog);
}
function impacto() {
  agito(.5, .34, 2.4);
  for (const e of [ceu, viva.firstElementChild]) { e.classList.remove("treme"); void e.offsetWidth; e.classList.add("treme"); }
}
function conta0() {
  const fim = $$("[data-conta]"), t0 = performance.now();
  if (calmo.matches) return;
  const f = t => {
    if (cenaViva !== "peso") { fim.forEach(e => e.textContent = e.dataset.conta); return; }
    const q = clamp((t - t0) / 1500), k = 1 - Math.pow(1 - q, 4);
    fim.forEach(e => e.textContent = Math.round(lerp(+e.dataset.de, +e.dataset.conta, k)));
    if (q < 1) requestAnimationFrame(f);
  };
  requestAnimationFrame(f);
}
// Quem anda pelo teclado chega na cena do botão que recebeu o foco.
$("main").addEventListener("focusin", e => {
  const m = marcos.find(m => m.s === e.target.closest("section"));
  if (m?.presa && m.s !== viva) scrollTo({ top: lerp(m.y, m.fim, .3), behavior: "auto" });
});

/* ---------- Mouse: ondas na água e botões que puxam ---------- */
const rato = { x: 0, y: 0 }, onda = { x: .5, y: .3, f: 0, t: 0 };
function agito(x, y, f) { onda.x = x; onda.y = y; onda.f = f; onda.t = 0; acorda(); }
if (matchMedia("(hover:hover)").matches && !calmo.matches) {
  addEventListener("pointermove", e => {
    const x = e.clientX / innerWidth, y = 1 - e.clientY / innerHeight;
    rato.x = x - .5; rato.y = .5 - y;
    if (y < .36 && (onda.f < .12 || onda.t > .5)) agito(x, y, .55);
    if (cenaViva === "dia" && prog < .6) cena();
  }, { passive: true });
  $$(".botao").forEach(b => {
    b.addEventListener("pointermove", e => { const c = b.getBoundingClientRect(); b.style.translate = `${((e.clientX - c.x) / c.width - .5) * 16}px ${((e.clientY - c.y) / c.height - .5) * 12}px`; });
    b.addEventListener("pointerleave", () => { b.style.translate = ""; });
  });
}

/* ---------- Monumentos: letras e pilares em pé no mar, com reflexo ----------
   Um canvas 2D desenha; o céu usa como textura. Base da imagem = linha d'água. */
const mon = document.createElement("canvas"), mc = mon.getContext("2d");
const obra = { z: 0, queda: 0, vq: 0, chave: "", nome: "", sobe: 0, v: 0, luz: 0, w: 1, h: .4, a: 1, suja: true };
const pilares = [0, 0, 0, 0];
function pedeObra() {
  const pe = vis.pe;
  switch (cenaViva) {
    case "abre": return { nome: "A ILHA", h: pe ? .36 : .42, luz: 0 };
    case "foco": { const s = Math.round(1500 * (1 - suave(.08, .92, prog))); return { nome: `${String(Math.floor(s / 60)).padStart(2, "0")}:${String(s % 60).padStart(2, "0")}`, fixo: "tempo", h: pe ? .28 : .33, luz: 0 }; }
    case "mixer": if (fones) return { nome: "SHHH", h: pe ? .2 : .26, luz: 1 };
      return { nome: "pilares", fixo: "pilares", h: pe ? .28 : .30, luz: 1 };
    case "media": return { nome: VERSO[versoVivo], h: pe ? .27 : .32, luz: 1 };
    case "cores": return { nome: nomeCor, h: pe ? .3 : .36, luz: 1 };
    case "fim": return { nome: "É SUA", h: pe ? .3 : .38, luz: 0 };
  }
  return null;
}
const VERSO = ["CIDADE", "MAR", "NOITE", "AMANHÃ", "VENTO"];
function pinta3(nome, luz, tempoS) {
  const W = mon.width, H = mon.height;
  mc.setTransform(1, 0, 0, 1, 0, 0); mc.clearRect(0, 0, W, H);
  const cor = `rgb(${acento.map(Math.round).join(" ")})`;
  if (nome === "pilares") {
    const vs = $$(".canal input").map(i => +i.value / 100), n = 28, passo = W / n;
    mc.fillStyle = cor;
    for (let i = 0; i < n; i++) {
      const g = Math.floor(i / 7), alto = vs[g] * (.42 + .58 * Math.abs(Math.sin(tempoS * (1.6 + (i * 5 % 7) * .32) + i * 1.9)));
      const h = Math.max(.02, alto) * H;
      mc.beginPath(); mc.roundRect(i * passo + passo * .14 + (g - 1.5) * passo * .1, H - h, passo * .68, h + 40, passo * .3); mc.fill();
    }
    return;
  }
  mc.font = '800 400px "Funnel Display"'; mc.letterSpacing = "-10px"; mc.fillStyle = luz ? cor : "#0a0b10"; mc.textAlign = "center"; mc.textBaseline = "alphabetic";
  const m = mc.measureText(nome), larg = m.actualBoundingBoxLeft + m.actualBoundingBoxRight, alto = m.actualBoundingBoxAscent;
  const ex = Math.min(W * .97 / larg, H * .98 / alto * 1.05), ey = Math.min(H * .98 / alto, ex * 1.9);
  mc.setTransform(ex, 0, 0, ey, W / 2, H); mc.fillText(nome, (m.actualBoundingBoxLeft - m.actualBoundingBoxRight) / 2, 0);
}
/* Troca de monumento: o de antes afunda, o novo emerge. */
function obras(dt) {
  const q = pedeObra(), chave = q ? q.fixo || q.nome : "", troca = chave !== obra.chave;
  // Passou por dentro das letras: o zoom termina de sumir antes de qualquer troca, nunca volta ao começo.
  const dentro = troca && obra.chave === "A ILHA" && obra.z > .02;
  if (cenaViva === "abre") obra.z = suave(.25, 1, prog);
  else if (dentro) { obra.z = calmo.matches ? 1 : obra.z + (1.02 - obra.z) * (1 - Math.exp(-dt * 10)); if (obra.z >= .985) { obra.sobe = obra.v = obra.z = 0; } }
  else obra.z = 0;
  const some = dentro && obra.z > 0;
  const alvoS = !some && (troca || !q || intro.fase < 2) ? 0 : 1;
  if (calmo.matches) obra.sobe = alvoS; else if (!obra.queda) {
    obra.v += ((alvoS - obra.sobe) * (alvoS ? 34 : 70) - obra.v * (alvoS ? 8.6 : 16.5)) * dt; obra.sobe += obra.v * dt;
  }
  if (troca && obra.sobe < .03) {
    obra.chave = chave; obra.sobe = 0; obra.v = 0; obra.nome = "";
    if (q && intro.fase > 1) agito(.5, .34, 1.3);
  }
  if (q && chave === obra.chave) {
    obra.h = vis.justa ? Math.min(q.h, Math.max(.05, (marDa(cenaViva) - tetoDa() - 16) / vis.A)) : q.h; obra.luz = q.luz;
    const c = q.nome + (q.luz ? acento.map(Math.round) : "");
    if (c !== obra.nome || q.nome === "pilares") { obra.nome = c; pinta3(q.nome, q.luz, tempo); obra.suja = true; }
  }
  // Na saída da abertura, a câmera passa por entre as letras.
  const z = obra.z;
  obra.zoom = 1 + z * z * 5; obra.a = 1 - suave(.75, 1, z);
}
const doComeco = scrollY < 40 && !calmo.matches;
/* ---------- Abertura: o cometa chega em órbita, bate e a ilha nasce ----------
   A mesma física do app (Core/Motion/CometIntro.cs), com o laço do tamanho da tela. */
const intro = { fase: doComeco ? 0 : 9, t: -.25, pronta: false, voo: 2.35, gotas: null };
const tela = doComeco ? document.createElement("canvas") : null, tc = tela?.getContext("2d");
const ceuLuz = [70, 168, 255], violeta = [172, 104, 255], branco = [255, 255, 255];
const misto = (a, b, t) => a.map((v, i) => lerp(v, b[i], t)), tinta = (c, a) => `rgb(${c.map(Math.round).join(" ")}/${a.toFixed(3)})`;
const aurora = u => u < .14 ? misto(branco, acento, u / .14) : u < .5 ? misto(acento, ceuLuz, (u - .14) / .36) : misto(ceuLuz, violeta, (u - .5) / .5);
const acaso = (i, s) => { const v = Math.sin(i * 127.1 + s * 311.7) * 43758.5453; return v - Math.floor(v); };
const solta = u => 1 - Math.pow(1 - clamp(u), 3);
// Manchas de luz prontas: desenhar imagem custa muito menos que um degradê novo por quadro.
function mancha(...pontos) {
  const c = document.createElement("canvas"); c.width = c.height = 128; const x = c.getContext("2d"), g = x.createRadialGradient(64, 64, 0, 64, 64, 64);
  for (const [p, cor, a] of pontos) g.addColorStop(p, tinta(cor, a));
  x.fillStyle = g; x.fillRect(0, 0, 128, 128); return c;
}
const luzes = tc && {
  halo: mancha([0, acento, .6], [.4, acento, .2], [1, acento, 0]), nucleo: mancha([0, branco, 1], [.35, misto(acento, branco, .4), .8], [.7, acento, .25], [1, acento, 0]),
  azul: mancha([0, ceuLuz, .6], [.4, ceuLuz, .18], [1, ceuLuz, 0]), brilho: mancha([0, branco, 1], [.3, branco, .35], [1, branco, 0]),
  clarao: mancha([0, branco, 1], [.2, branco, .85], [.48, acento, .45], [1, acento, 0]),
  onda: mancha([0, acento, 0], [.55, acento, 0], [.85, acento, .1], [.94, ceuLuz, .4], [.972, branco, .95], [1, ceuLuz, 0]),
  onda2: mancha([0, violeta, 0], [.45, violeta, 0], [.78, violeta, .28], [1, violeta, 0]),
  fita: Array.from({ length: 14 }, (_, j) => { const c = aurora(Math.max(.14, j / 13)); return mancha([0, c, .3 - .18 * j / 13], [.5, c, .08], [1, c, 0]); }),
};
function carimbo(m, x, y, rx, ry = rx, a = 1) { if (a > .004 && rx > 0) { tc.globalAlpha = Math.min(1, a); tc.drawImage(m, x - rx, y - ry, rx * 2, ry * 2); } }
const palco = { L: 0, A: 0, S: 1, x: 0, y: 32, rx: 0, ry: 0, sk: 0, mar: 0 };
function armaPalco() {
  const d = Math.min(devicePixelRatio || 1, vis.pe ? 2 : 1.5), { L, A, pe } = vis;
  tela.width = L * d; tela.height = A * d; tc.setTransform(d, 0, 0, d, 0, 0);
  Object.assign(palco, { L, A, x: L / 2, S: clamp(Math.min(L / 620, A / 420), .85, 2.3), rx: Math.min(L * (pe ? .3 : .34), 620), ry: Math.min(A * .27, marDa("abre") * .44), sk: pe ? .16 : .28, mar: marDa("abre") });
}
/* t de 0 a 1. Um terço de volta para chegar de fora da tela (passa por trás da bolinha) e a volta inteira até a batida. */
function pose(t) {
  t = clamp(t);
  const a = 1.2, f = 2.3, g = (a + (3 - 2 * a - f + (a + f - 2) * t) * t) * t, volta = -.36 + 1.36 * g;
  const fi = -Math.PI / 2 + Math.PI * 2 * volta, longe = 1 + 1.7 * Math.pow(1 - clamp(t / .3), 2);
  const by = palco.ry * Math.sin(fi) * longe + palco.ry, bx = palco.rx * Math.cos(fi) * longe;
  return { x: palco.x + bx + palco.sk * by, y: palco.y + by, z: 1 + .34 * Math.sin(fi), volta };
}
function bolinha(t, tempoS) {
  const u = (t - .03) / .1; if (u <= 0) return;
  const b = Math.min(1, u) - 1, treme = clamp((t - .9) / .1), r = 23 * (1 + 2.4 * b * b * b + 1.4 * b * b) * (1 - .12 * treme * treme);
  if (r < 1) return;
  const p = pose(t - .015), dx = p.x - palco.x, dy = p.y - palco.y, d = Math.hypot(dx, dy) + 1e-3, q = d / (d + 70), lx = dx / d * q, ly = dy / d * q;
  tc.globalCompositeOperation = "source-over"; carimbo(luzes.halo, palco.x, palco.y, r * 2.4, r * 2.4, .45);
  tc.globalAlpha = 1;
  const g = tc.createRadialGradient(palco.x - r * .1, palco.y - r * .6, 0, palco.x, palco.y, r); g.addColorStop(0, "#34363f"); g.addColorStop(.6, "#17181d"); g.addColorStop(1, "#0a0b10");
  tc.fillStyle = g; tc.beginPath(); tc.arc(palco.x, palco.y, r, 0, 7); tc.fill();
  const e = tc.createLinearGradient(palco.x - lx * r, palco.y - ly * r, palco.x + lx * r, palco.y + ly * r); e.addColorStop(0, tinta(acento, .15)); e.addColorStop(1, tinta(acento, .95));
  tc.strokeStyle = e; tc.lineWidth = 1.4; tc.stroke();
  // Olhos: seguem o cometa, piscam quando ele está longe, arregalam na volta e apertam antes da pancada.
  const medo = suave(.72, .86, t), pisca = 1 - .95 * Math.pow(Math.sin(clamp((t - .5) / .09) * Math.PI), 2), abre = suave(.08, .16, t) * pisca * (1 - .92 * suave(.95, .985, t));
  const v = POSES.aberto, f = POSES.fechado, k = r * .0215;
  tc.save(); tc.translate(palco.x + lx * r * .3, palco.y + ly * r * .3); tc.scale(k, k * (1 + .35 * medo)); tc.fillStyle = "#fff";
  for (const s of [-1, 1]) { const c = i => [lerp(f[i * 2], v[i * 2], abre) * s, lerp(f[i * 2 + 1], v[i * 2 + 1], abre)]; tc.beginPath(); tc.moveTo(...c(0)); tc.bezierCurveTo(...c(1), ...c(2), ...c(3)); tc.bezierCurveTo(...c(4), ...c(5), ...c(6)); tc.bezierCurveTo(...c(7), ...c(8), ...c(0)); tc.fill(); }
  tc.restore();
}
function noMar(x, y, forca, larg) {
  // O reflexo quebra em riscos deitados na água.
  const alto = clamp(1 - (palco.mar - y) / palco.mar);
  for (let i = 0; i < 6; i++) { const k = i / 5, yy = palco.mar + 8 + k * k * (palco.A - palco.mar) * .6; carimbo(i % 2 ? luzes.azul : luzes.halo, x + Math.sin(intro.t * (3 + i) + i * 2) * (4 + 14 * k), yy, larg * (.45 + k * .8), 3 + 7 * k, forca * (.45 + .55 * alto) * (1 - k * .75)); }
}
function voo(t) {
  const vao = .2, n = 72, lit = clamp(t / .06), cam = [];
  for (let k = 0; k <= n; k++) cam.push(pose(t - vao * k / n));
  const cabeca = cam[0], atras = cabeca.volta < .4;
  const carga = Math.pow(clamp((t - .68) / .32), 2);
  tc.globalCompositeOperation = "lighter";
  if (t < 1) carimbo(luzes.nucleo, palco.x, palco.y, (12 + 60 * carga) * palco.S * .7, undefined, carga);
  if (!atras && t < 1.02) bolinha(Math.min(t, 1));
  tc.globalCompositeOperation = "lighter";
  for (let j = 13; j >= 0; j--) { const q = t - vao * j / 13; if (q > 0 && q < 1) { const p = pose(q); carimbo(luzes.fita[j], p.x, p.y, (18 + 26 * j / 13) * p.z * palco.S * .8, undefined, lit); } }
  tc.lineCap = "round"; tc.globalCompositeOperation = "source-over";
  for (let k = n - 1; k >= 0; k--) {
    const nova = t - vao * k / n, velha = t - vao * (k + 1) / n; if (velha >= 1 || velha <= 0 || nova <= 0) continue;
    const u = (k + .5) / n, a = cam[k], b = cam[k + 1], l = (.4 + 10 * Math.pow(1 - u, 1.5)) * a.z * (.6 + palco.S * .3);
    tc.globalAlpha = lit; tc.strokeStyle = tinta(aurora(u), clamp((.4 + 9 * Math.pow(1 - u, 1.5) - .35) / 1.25)); tc.lineWidth = l;
    tc.beginPath(); tc.moveTo(b.x, b.y); tc.lineTo(a.x, a.y); tc.stroke();
  }
  tc.globalCompositeOperation = "lighter";
  // Poeira: solta-se do cometa, cintila e é sugada para o ponto da batida.
  const suga = Math.pow(clamp((t - .68) / .305), 3);
  if (t < 1) for (let i = 0; i < 80; i++) {
    const nasce = .05 + .87 * (i + acaso(i, 1)) / 80; if (t <= nasce) continue;
    const idade = (t - nasce) * intro.voo, vida = nasce > .45 ? (1 - nasce) * intro.voo : .5 + .6 * acaso(i, 2); if (idade >= vida) continue;
    const o = pose(nasce), o2 = pose(nasce + .004), an = Math.atan2(o2.y - o.y, o2.x - o.x), ao = 26 + 80 * acaso(i, 3), la = (acaso(i, 4) - .5) * 130;
    let x = o.x + (Math.cos(an) * ao - Math.sin(an) * la) * idade, y = o.y + (Math.sin(an) * ao + Math.cos(an) * la) * idade + 26 * idade * idade;
    x += (palco.x - x) * suga; y += (palco.y - y) * suga;
    const u = idade / vida, a = clamp(idade / .05) * (1 - u * u * u) * (.7 + .3 * Math.sin(idade * (16 + 14 * acaso(i, 5)) + i)), s = (.8 + 1.6 * acaso(i, 6)) * o.z;
    carimbo(i % 3 === 2 ? luzes.azul : luzes.halo, x, y, s * 6, undefined, a * .9); carimbo(luzes.brilho, x, y, s * 1.9, undefined, a);
  }
  if (t < 1) {
    const { x, y, z } = cabeca, s = z * (.5 + palco.S * .45);
    carimbo(luzes.halo, x, y, 62 * s, undefined, lit); carimbo(luzes.brilho, x, y, 58 * s, 2.4 * s, lit * .9); carimbo(luzes.nucleo, x, y, 20 * s, undefined, lit); carimbo(luzes.brilho, x, y, 9 * s, undefined, lit);
    noMar(x, y, .55 * lit, 110 * s);
  }
  if (atras) bolinha(t);
}
function contorno(ao, w, h, r) { // metade direita da pílula, do centro do topo ao centro da base
  r = Math.min(r, h / 2, w / 2); const reta = w / 2 - r, arco = r * Math.PI / 2, lado = h - 2 * r; let d = ao * (2 * reta + 2 * arco + lado);
  if (d <= reta) return [d, 0]; d -= reta;
  if (d < arco) return [reta + r * Math.sin(d / r), r - r * Math.cos(d / r)]; d -= arco;
  if (d <= lado) return [w / 2, r + d]; d -= lado;
  if (d < arco) return [reta + r * Math.cos(d / r), h - r + r * Math.sin(d / r)]; d -= arco;
  return [Math.max(0, reta - d), h];
}
function batida(s) {
  const { x, y, S, L, A } = palco;
  tc.globalCompositeOperation = "lighter";
  const au = clamp(s / .06) * Math.pow(1 - clamp(s / 1.3), 2); carimbo(luzes.halo, x, y, 420 * S * .7, 240 * S * .7, au);
  for (const [m, atraso, f] of [[luzes.onda, 0, 1], [luzes.onda2, .1, .8], [luzes.onda, .24, .45]]) { if (s < atraso) continue; const u = clamp((s - atraso) / 1.05), r = Math.max(L * .62, 300 * S) * (.05 + .95 * solta(u)); carimbo(m, x, y, r, r * .62, Math.pow(1 - u, 1.7) * f); }
  { const u = clamp(s / .55), m = L * .55 * (.2 + .8 * solta(u)), a = (1 - u) * (1 - u); carimbo(luzes.azul, x, y, m * .8, 22, a); carimbo(luzes.brilho, x, y, m, 4.5, a); }
  { const u = clamp(s / .4), a = (1 - u) * (1 - u); carimbo(luzes.clarao, x, y, 170 * S * (.35 + .65 * solta(u)), undefined, a); if (a > .01) { tc.globalAlpha = .32 * a; tc.fillStyle = "#fff"; tc.fillRect(0, 0, L, A); } noMar(x, palco.mar * .8, a * 1.1, L * .4); }
  tc.lineCap = "round";
  for (let i = 0; i < 96; i++) {
    const q = s - .07 * acaso(i, 16), vida = .45 + .75 * acaso(i, 11); if (q <= 0 || q >= vida) continue;
    const an = Math.PI * (-.06 + 1.12 * clamp((i + 3 * acaso(i, 12) - 1) / 96)), b = acaso(i, 13), v = (140 + 800 * b * b) * (1 + .25 * Math.cos(an)) * S * .85, arr = w => (1 - Math.exp(-3.6 * w)) / 3.6;
    const X = w => x + Math.cos(an) * (70 + v * arr(w)), Y = w => y + Math.sin(an) * (13 + v * .85 * arr(w)) + 150 * w * w, u = q / vida, a = clamp(q / .04) * (1 - u * u) * (.55 + .45 * acaso(i, 15)), at = Math.max(0, q - .045), la = (.9 + 1.9 * acaso(i, 14)) * (1 - .5 * u);
    carimbo(i % 4 ? luzes.halo : luzes.azul, X(q), Y(q), la * 6, undefined, a * .8);
    tc.globalAlpha = a; tc.strokeStyle = tinta(misto(i % 4 ? acento : ceuLuz, branco, clamp((a - .3) / .6)), 1); tc.lineWidth = la; tc.beginPath(); tc.moveTo(X(at), Y(at)); tc.lineTo(X(q), Y(q)); tc.stroke();
  }
  // Eclipse: a luz desce pelos dois lados da ilha e se encontra embaixo.
  const u = s / 1.25; if (u < 1) { const cab = 1.12 * solta(s / .6), w = forma.w.v, h = forma.h.v; for (let i = 0; i < 64; i++) {
    const ao = i / 63, d = (ao - cab) / .14, a = clamp(Math.exp(-d * d) * clamp(1.6 * (1 - u)) * (1 - u) + (ao < cab ? .7 * Math.pow(1 - u, 1.5) : 0)); if (a < .01) continue;
    const [cx, cy] = contorno(ao, w, h, forma.r.v), m = luzes.fita[Math.min(13, Math.floor(ao * 13))];
    for (const l of [-1, 1]) { carimbo(m, x + l * cx, forma.y.v + cy, 20, undefined, a * 1.6); carimbo(luzes.brilho, x + l * cx, forma.y.v + cy, 5, undefined, a * .8); } } }
}
function espirro(s) { // água que sobe quando as letras batem no mar
  const larg = Math.min(palco.L * .95, obra.h * palco.A * mon.width / mon.height) / 2;
  tc.globalCompositeOperation = "source-over";
  for (let i = 0; i < 210; i++) {
    const vida = .6 + .7 * acaso(i, 21); if (s >= vida) continue;
    const l = acaso(i, 22) * 2 - 1, v = palco.A * (.28 + .5 * acaso(i, 23) * (1 - .4 * l * l)), x = palco.x + l * larg + (l * 90 + (acaso(i, 24) - .5) * 120) * s, y = palco.mar - v * s + palco.A * .78 * s * s;
    if (y > palco.mar + 14) continue;
    const r = (1.4 + 4 * Math.pow(acaso(i, 25), 2)) * Math.min(1.3, .7 + palco.S * .25) * (1 - .4 * s / vida); tc.globalAlpha = .85 * (1 - s / vida); tc.fillStyle = "#e9f3ff"; tc.beginPath(); tc.ellipse(x, y, r, r * 1.5, 0, 0, 7); tc.fill();
  }
}
function nasceIlha() {
  intro.fase = 1; intro.t = intro.voo; raiz.classList.remove("antes");
  posiciona(); forma.w.v = 60; forma.h.v = 24; forma.r.v = 12; forma.y.v = 20; forma.w.s = 900; forma.y.s = 120; veste();
  reage("arregalado", 1000); agito(.5, .34, 1.6);
  ceu.classList.remove("treme"); void ceu.offsetWidth; ceu.classList.add("treme");
}
function mostraTexto() { intro.fase = 3; intro.t3 = intro.t; viva?.classList.add("on"); }
// Primeira visita: a placa de vídeo prepara cada tipo de desenho uma vez, e isso engasga. Tudo passa antes, quase
// invisível, na noite parada; o cometa só sai quando os quadros firmam (ou em 0,9 s, no máximo).
function aquece(passou) {
  intro.esquenta = (intro.esquenta || 0) + passou; intro.firmes = passou < .034 ? (intro.firmes || 0) + 1 : 0; const n = intro.n = (intro.n || 0) + 1;
  tc.clearRect(0, 0, palco.L, palco.A); tela.style.opacity = .004;
  voo([.12, .5, .8, .97][n % 4]); batida([.05, .2, .5][n % 3]); espirro(.3);
  if (intro.firmes > 9 && n > 14 || intro.esquenta > .9) { intro.quente = true; tela.style.opacity = 1; tc.clearRect(0, 0, palco.L, palco.A); }
}
function passoIntro(dt, passou) {
  if (intro.fase > 4 || !intro.pronta) return;
  if (!intro.quente && intro.t < intro.voo) return aquece(passou);
  tela.style.opacity = 1;
  intro.t += dt;
  const F = intro.voo, naAbre = cenaViva === "abre";
  if (intro.fase === 0 && intro.t >= F) nasceIlha();
  if (intro.fase === 1 && (intro.t >= F + .5 && (!preparando && performance.now() - prontoEm > 250 || intro.t > F + 2.5) || !naAbre)) {
    intro.fase = 2;
    if (naAbre && U) { obra.queda = .78; obra.vq = 0; obra.sobe = 1; obra.v = 0; } else mostraTexto();
  }
  if (obra.queda > 0) {
    obra.vq += 3.9 * dt; obra.queda -= obra.vq * dt;
    if (obra.queda <= 0 || !naAbre) {
      obra.queda = 0; obra.v = -2.1; intro.gotas = intro.t; agito(.5, .35, 3); if (intro.fase === 2) mostraTexto();
      if (naAbre) { forma.y.s -= 420; reage("arregalado", 700); ceu.classList.remove("treme"); void ceu.offsetWidth; ceu.classList.add("treme"); }
    }
  }
  // Na tela justa a ilha aberta taparia as letras: ela espera o toque.
  if (intro.fase === 3 && intro.t > intro.t3 + 1.7) { intro.fase = 4; if (naAbre && estado === "pilula" && !vis.justa) abre(3000); }
  if (intro.fase === 4 || !naAbre && intro.fase > 1) { intro.fase = 9; tela.remove(); return; }
  tc.clearRect(0, 0, palco.L, palco.A);
  // Estrelas de reserva enquanto o céu de verdade não chega.
  const falta = (U ? 1 - clamp((performance.now() - prontoEm) / 500) : 1) * (1 - suave(3.6, 5.7, horaVista));
  if (falta > .01) { tc.globalCompositeOperation = "source-over"; tc.fillStyle = "#dfe6ff"; for (let i = 0; i < 150; i++) { tc.globalAlpha = falta * (.25 + .6 * acaso(i, 33)); const r = 1 + acaso(i, 34); tc.fillRect(acaso(i, 31) * palco.L, acaso(i, 32) * palco.mar * .9, r, r); } }
  if (intro.t > 0) { const t = intro.t / F; if (t < 1.2) voo(t); if (intro.fase > 0) batida(intro.t - F); if (intro.gotas) espirro(intro.t - intro.gotas); }
}
// Quem tem pressa não espera: rolar, clicar ou teclar leva direto para a batida.
function pula() { if (intro.fase === 0) { intro.pronta = true; intro.t = Math.max(intro.t, intro.voo); acorda(); } }
if (tela) {
  tela.id = "cometa"; tela.setAttribute("aria-hidden", "true"); document.body.append(tela); raiz.classList.add("antes"); armaPalco();
    for (const e of ["wheel", "touchmove", "keydown", "pointerdown"]) addEventListener(e, pula, { passive: true });
  addEventListener("scroll", () => scrollY > 30 && pula(), { passive: true });
}

/* ---------- Céu ---------- */
const hex = s => s.split(" ").map(c => rgb("#" + c).map(v => v / 255)).flat();
const CEU = [ // hora, alto, horizonte, longe, mar
  [3, "070b22 1c2d62 111c46 080c26"], [5, "101a4a a0506a 3a2c66 0a1538"], [7, "2a5fc4 ffcf9a 5a7fc0 0a2a5e"], [8.6, "2466d0 ffe6c4 4a86cf 083066"], [10.2, "1c68d8 c9ebff 3f8ad2 07366f"], [12, "1766d6 bfe8ff 3a8ed6 063a74"], [15.3, "2a66c4 ffe2a8 5d8fc0 0a3566"],
  [16.9, "4a4fae ffb074 a0688a 2a2a62"], [17.6, "49399a f08258 8a4078 34205c"], [18.1, "392a7c 9c3d56 64285f 271443"], [18.8, "2a1f62 964060 562560 211040"], [20.4, "10113a 472f84 251c58 0e0c2c"], [22, "070b22 1c2d62 111c46 080c26"],
  [26, "050817 122048 0d1638 060a1e"], [28.6, "141a42 5c4a8c 2f2b62 10123a"], [29.7, "4a5ab0 f5938c 8a6aa6 1c1f58"], [31, "3a66cc ffd0a4 6f82c4 0d2a60"]
].map(([h, c]) => [h, hex(c)]);
const cor = new Float32Array(12);
function paleta(h) {
  let i = 0; while (i < CEU.length - 2 && CEU[i + 1][0] < h) i++;
  const [a, ca] = CEU[i], [b, cb] = CEU[i + 1], t = clamp((h - a) / (b - a));
  for (let n = 0; n < 12; n++) cor[n] = lerp(ca[n], cb[n], t);
}
const ceu = $("#ceu"), gl = ceu.getContext("webgl", { alpha: false, antialias: false, powerPreference: "low-power", failIfMajorPerformanceCaveat: true });
// Céu e mar são dois programas: preparados ao mesmo tempo, ficam prontos na metade do tempo de um só.
const GLSL = `precision highp float;
uniform vec2 R;uniform float T,H,N,M,V,D;uniform vec3 C[4],A;uniform vec3 S,W,O;uniform vec4 Q;uniform float Z,L,G,Y,F;uniform sampler2D B;
float h1(vec2 p){p=fract(p*vec2(123.34,456.21));p+=dot(p,p+45.32);return fract(p.x*p.y);}
float n2(vec2 p){vec2 i=floor(p),f=fract(p);f=f*f*(3.-2.*f);return mix(mix(h1(i),h1(i+vec2(1,0)),f.x),mix(h1(i+vec2(0,1)),h1(i+vec2(1,1)),f.x),f.y);}
float morro(float x,float c,float w,float a){float d=(x-c)/w;float b=max(0.,1.-d*d);return a*b*sqrt(b)*(.62+.3*n2(vec2(x*8.+c*7.,c))+.14*n2(vec2(x*23.,c*3.)));}
float ilhas(float x){return max(max(morro(x,.42,.46,.06),morro(x,.66,.22,.125)),max(max(morro(x,2.6,.5,.045),morro(x,3.45,.3,.115)),max(morro(x,3.85,.55,.06),morro(x,5.3,.5,.1))));}
vec4 obra(vec2 t){if(t.x<=.002||t.x>=.998||t.y<=(Q.y>.001?.004:-.2)||t.y>=.995)return vec4(0);return texture2D(B,vec2(t.x,max(t.y,.006)));}
`;
const FRAG_CEU = GLSL + `void main(){
 vec2 u=gl_FragCoord.xy/R;u.y+=G*(.022*sin(Y*.55)*(u.x-.5)+.008*sin(Y*.9));float asp=R.x/R.y;vec2 p=vec2(u.x*asp,u.y);
 float y=clamp((u.y-Z)/(1.-Z),0.,1.);
 vec3 c=mix(C[1],C[0],pow(y,.62));
 // nuvens compridas e lentas; de noite quase somem
 float nv=n2(vec2(p.x*1.1+T*.012,p.y*4.2-T*.004)+n2(p*2.3+T*.01)*.8);
 c=mix(c,mix(C[1],vec3(1),.35*(1.-N)),smoothstep(.52,.95,nv)*(.42-.32*N)*smoothstep(1.,.35,u.y));
 // noite: aurora na cor da ilha, estrelas e uma cadente de vez em quando
 if(N>.01){
  float f1=n2(vec2(p.x*1.3+T*.05,T*.06)),f2=n2(vec2(p.x*2.1-T*.04,T*.05+9.));
  float c1=Z+.13+.2*f1,c2=Z+.24+.22*f2;
  float r1=n2(vec2(p.x*16.+f1*9.,T*.35)),r2=n2(vec2(p.x*11.-f2*8.,T*.28+4.));
  float a1=smoothstep(c1-.025,c1+.012,u.y)*exp(-max(0.,u.y-c1)*5.5)*(.3+.7*r1)*smoothstep(.12,.6,f2);
  float a2=smoothstep(c2-.03,c2+.015,u.y)*exp(-max(0.,u.y-c2)*4.5)*(.3+.7*r2)*smoothstep(.12,.6,f1);
  c+=N*L*(A*a1*.62+mix(A,vec3(.5,.3,1.),.65)*a2*.5);
  float ct=floor(T/4.),cf=fract(T/4.)*5.;vec2 co=vec2(asp*(.15+.7*h1(vec2(ct,2.))),.78+.18*h1(vec2(ct,5.)))+vec2(.42,-.16)*cf*.8,cd=p-co;
  float al=dot(cd,normalize(vec2(-.42,.16))),pe=abs(dot(cd,normalize(vec2(.16,.42))));
  c+=N*step(cf,1.)*smoothstep(.0016,0.,pe)*smoothstep(.0,.004,al)*smoothstep(.16,0.,al)*(1.-cf);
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
  float f=F;vec2 k=q/r;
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
 c*=mix(vec3(1),vec3(.62,.66,.76),G*.75*(1.-N));
 // ilhas ao longe
 float hz=Z+G*(.026*sin(p.x*5.3+Y*1.1)+.015*sin(p.x*11.-Y*1.6)+.026*(n2(vec2(p.x*9.+Y*.9,Y*.5))-.5)),x=p.x+H;
 float t=ilhas(x)-(u.y-hz);
 vec3 terra=mix(C[2],C[3],.55);
 vec2 ot=vec2((p.x-Q.x*asp)/Q.z+.5,0.);
 if(u.y>=hz){
  c=mix(c,mix(terra,C[1],.5*smoothstep(.05,0.,u.y-hz)),smoothstep(-.0012,.0022,t));
  // monumento: preto como a ilha, com a borda acesa pelo sol; ou de luz, na cor dela
  ot.y=(u.y-hz-Q.y)/Q.w+1.-O.x;
  vec4 m=obra(ot);
  if(m.a>.01){
   vec2 ds=normalize(vec2(S.x*asp,S.y)-p+1e-4);
   float bo=m.a-obra(ot+vec2(ds.x/Q.z,ds.y/Q.w)*.0045).a;
   vec3 mc=m.rgb/max(m.a,.001);
   vec3 k=mix(mc+C[0]*.16*ot.y+sol*max(0.,bo)*1.1*(1.-N),mc*(.62+.45*ot.y)+max(0.,bo)*.35,O.y);
   c=mix(c,k,m.a*O.z);
  }
  if(O.y>.01&&ot.x>-.1&&ot.x<1.1)c+=A*O.y*O.x*O.z*.10*exp(-max(0.,ot.y-.9)*2.5)*smoothstep(-.1,.1,ot.x)*smoothstep(1.1,.9,ot.x)*(1.-m.a);
 }
 c+=(h1(gl_FragCoord.xy+fract(T)*61.)-.5)*.022;
 gl_FragColor=vec4(c,1);
}`;
const FRAG_MAR = GLSL + `void main(){
 vec2 u=gl_FragCoord.xy/R;u.y+=G*(.022*sin(Y*.55)*(u.x-.5)+.008*sin(Y*.9));float asp=R.x/R.y;vec2 p=vec2(u.x*asp,u.y);
 float r=S.z;vec3 c;
 vec3 sol=mix(vec3(1.,.985,.93),vec3(1.,.80,.52),V);
 // ilhas ao longe
 float hz=Z+G*(.026*sin(p.x*5.3+Y*1.1)+.015*sin(p.x*11.-Y*1.6)+.026*(n2(vec2(p.x*9.+Y*.9,Y*.5))-.5)),x=p.x+H;
 float t=ilhas(x)-(u.y-hz);
 vec3 terra=mix(C[2],C[3],.55);
 vec2 ot=vec2((p.x-Q.x*asp)/Q.z+.5,0.);
 if(u.y>=hz)discard;
 {
  // mar: ondas em perspectiva, que somem perto do horizonte para não cintilar
  float k=(hz-u.y)/hz,z=1./(k*.9+.045);
  vec2 w=vec2((p.x-.5*asp)*z*1.5+H*3.,z*5.5+Y*.32);w.y+=G*1.1*sin(w.x*.55+Y*.8)+G*.5*sin(w.x*1.3-Y*1.1);
  float o1=n2(w+vec2(Y*.12,0.)),o2=n2(w*vec2(1.9,2.6)-vec2(Y*.17,Y*.22)),o3=n2(w*vec2(4.6,6.)+vec2(Y*.3,0.));
  float onda=(o1*.5+o2*.32+o3*.18-.5)*smoothstep(0.,.16,k)*(1.+1.1*G);
  float espuma=G*smoothstep(.20,.42,onda)*smoothstep(.35,.75,o3)*smoothstep(1.,.35,k);
  // onda do mouse e dos mergulhos
  vec2 wd=vec2(p.x-W.x*asp,(u.y-W.y)*3.2);float wl=length(wd),wi=W.z>.01?sin(wl*70.-T*11.)*exp(-wl*5.5)*W.z:0.;
  onda+=wi*.42*smoothstep(0.,.1,k);
  vec3 mar=mix(mix(C[1],C[2],.55),C[3],pow(clamp(k*1.15,0.,1.),.55));
  mar=mix(mar,mix(C[2],C[1],.6),smoothstep(.02,.34,onda)*.5*max(0.,1.-1.7*k));
  mar*=mix(1.,mix(.62,.85,N),smoothstep(.06,.34,k));
  mar=mix(mar,mar*.86,smoothstep(.0,-.3,onda)*.8);
  // reflexo das ilhas
  mar=mix(mar,terra,.42*smoothstep(-.004,.012,ilhas(x+onda*.05)*.8-(hz-u.y)));
  mar*=1.-.28*G*smoothstep(.1,-.3,onda);mar=mix(mar,vec3(.86,.93,.97),espuma*.62);
  // reflexo do monumento, quebrado pelas ondas
  float oa=0.;
  if(O.x>.02){
   vec2 rt=vec2(ot.x+onda*(.012+.10*k)/Q.z*1.4,(hz-u.y-Q.y)/(Q.w*.92)+1.-O.x+onda*.10*k);
   vec4 m=obra(rt);oa=m.a*O.z*mix(.80-.42*rt.y,max(0.,.72-1.5*rt.y),O.y);
   mar=mix(mar,m.rgb/max(m.a,.001)*mix(1.,.72,O.y)+C[3]*.12,oa);
  }
  // caminho de luz do sol ou do Orb
  float dx=(p.x-S.x*asp)/(r*(.55+2.1*k)),fx=exp(-dx*dx);
  float br=smoothstep(.10-.22*fx,.34,onda+.10*(1.-k))*fx;
  float alto=smoothstep(hz-.1,hz+.06,S.y);
  vec3 lu=mix(sol,mix(A,vec3(.55,.6,1.),.45+.45*sin(T*.7+k*7.)),M);
  mar=mix(mar,lu,(1.-oa*.9)*smoothstep(.42,.1,k)*br*alto*mix(.8*(1.-N),.34*smoothstep(.34,.02,k),M));
  mar+=lu*fx*.10*smoothstep(.42,.1,k)*alto*max(M*.4*smoothstep(.6,0.,k),1.-max(N,M));
  mar+=(A*N*L*.16+vec3(.10)*max(0.,wi))*smoothstep(-.02,.3,onda)*(1.-oa);
  c=mix(mar,C[1],.7*smoothstep(.045,0.,k)*(1.-oa));
 }
 c+=(h1(gl_FragCoord.xy+fract(T)*61.)-.5)*.022;
 gl_FragColor=vec4(c,1);
}`;
let U = null, preparando = false, prontoEm = 0;
const NOMES = ["R", "T", "H", "N", "M", "V", "D", "C", "A", "S", "W", "O", "Q", "Z", "L", "B", "G", "Y", "F"];
/* O navegador leva segundos para preparar o céu na primeira visita. Em segundo plano, a página segue viva: até lá
   aparece o céu em CSS, e o desenhado entra por cima. */
function monta() {
  if (!gl) return;
  // Desenho por software (sem placa de vídeo): vale mais a página leve, com o céu em CSS.
  const info = gl.getExtension("WEBGL_debug_renderer_info");
  if (info && /swiftshader|llvmpipe|basic render/i.test(gl.getParameter(info.UNMASKED_RENDERER_WEBGL))) return;
  const ext = gl.getExtension("KHR_parallel_shader_compile"), sh = (t, f) => { const o = gl.createShader(t); gl.shaderSource(o, f); gl.compileShader(o); return o; };
  const ps = [FRAG_CEU, FRAG_MAR].map(f => {
    const p = gl.createProgram(); gl.attachShader(p, sh(gl.VERTEX_SHADER, "attribute vec2 a;void main(){gl_Position=vec4(a,0,1);}")); gl.attachShader(p, sh(gl.FRAGMENT_SHADER, f));
    gl.bindAttribLocation(p, 0, "a"); gl.linkProgram(p); return p;
  });
  preparando = true; ceu.style.opacity = 0;
  const olha = () => {
    if (gl.isContextLost()) { preparando = false; return; }
    if (ext && ps.some(p => !gl.getProgramParameter(p, ext.COMPLETION_STATUS_KHR))) return void setTimeout(olha, 30);
    preparando = false;
    for (const p of ps) if (!gl.getProgramParameter(p, gl.LINK_STATUS)) { console.warn("céu:", gl.getProgramInfoLog(p)); ceu.style.visibility = "hidden"; acorda(); return; }
    gl.bindBuffer(gl.ARRAY_BUFFER, gl.createBuffer()); gl.bufferData(gl.ARRAY_BUFFER, new Float32Array([-1, -1, 3, -1, -1, 3]), gl.STATIC_DRAW);
    gl.enableVertexAttribArray(0); gl.vertexAttribPointer(0, 2, gl.FLOAT, false, 0, 0);
    gl.bindTexture(gl.TEXTURE_2D, gl.createTexture()); obra.suja = true; obra.nome = "";
    for (const [k, v] of [[gl.TEXTURE_WRAP_S, gl.CLAMP_TO_EDGE], [gl.TEXTURE_WRAP_T, gl.CLAMP_TO_EDGE], [gl.TEXTURE_MIN_FILTER, gl.LINEAR], [gl.TEXTURE_MAG_FILTER, gl.LINEAR]]) gl.texParameteri(gl.TEXTURE_2D, k, v);
    gl.pixelStorei(gl.UNPACK_FLIP_Y_WEBGL, true); gl.pixelStorei(gl.UNPACK_PREMULTIPLY_ALPHA_WEBGL, true); gl.enable(gl.SCISSOR_TEST);
    U = ps.map(p => Object.assign(Object.fromEntries(NOMES.map(n => [n, gl.getUniformLocation(p, n)])), { p }));
    prontoEm = performance.now(); telaCheia(); desenhaCeu(horaVista); ceu.style.opacity = 1; acorda();
  };
  olha();
}
// Celular tem tela densa e pequena: 2x fica nítido e ainda desenha menos pontos que um monitor.
let nitidez = Math.min(devicePixelRatio || 1, vis.pe || vis.justa ? 2 : 1.25);
const piso = Math.min(devicePixelRatio || 1, vis.pe || vis.justa ? 1.5 : .9);
function telaCheia() {
  const [w, h] = vis.pe ? [1536, 768] : [1800, 560];
  if (mon.width !== w) { mon.width = w; mon.height = h; obra.nome = ""; }
  ceu.width = Math.round(vis.L * nitidez); ceu.height = Math.round(vis.A * nitidez); gl?.viewport(0, 0, ceu.width, ceu.height);
  if (U) desenhaCeu(horaVista);   // mudar o tamanho apaga o canvas: redesenha no mesmo quadro
}
ceu.addEventListener("webglcontextlost", e => { e.preventDefault(); U = null; });
ceu.addEventListener("webglcontextrestored", () => { monta(); acorda(); });

let revolto = 0, tempoMar = 20, faseOrb = 9, ratoV = 0, ceuEm = -9, zEm = 0, fundoEm = "", tempo = 20, vozVista = 0;
const caixaOrb = $("#orb-olhos"), horas = $$(".hora"), tema = $("meta[name=theme-color]");
function desenhaCeu(h) {
  paleta(h);
  const noite = suave(18.2, 20.4, h) * (1 - suave(28.6, 29.9, h)) + 1 - suave(3.6, 5.7, h), orb = suave(17.35, 17.95, h) * (1 - suave(18.9, 19.9, h));
  const L = vis.L / vis.A, estreito = vis.pe, baixa = !estreito && innerHeight < 830;
  // O sol nasce à esquerda e se põe no meio, onde vira o Orb; o da manhã seguinte nasce outra vez à esquerda.
  const madruga = h > 27, k = h < 7 ? [[4, .5, .1], [7, .5, .6]] : null;
  const via = madruga ? [[28.6, .5, .12], [31, .5, .6]] : k || [[7, .5, .6], [8.6, .3, .74], [12, .34, .84], [15.3, .7, .66], [17.6, .5, estreito ? .645 : baixa ? .65 : .60], [30, .5, estreito ? .645 : baixa ? .65 : .60]];
  let n0 = 0; while (n0 < via.length - 2 && via[n0 + 1][0] < h) n0++;
  const [ha, xa, ya] = via[n0], [hb, xb, yb] = via[n0 + 1], tt = suave(ha, hb, h);
  const sx = lerp(xa, xb, tt), Z = vis.Z; let sy = lerp(ya, yb, tt), rOrb = estreito ? .078 : baixa ? .09 : .112;
  if (vis.justa) {
    // O sol acompanha a linha do mar; o Orb fica no meio do vão entre a ilha e a água.
    const b = estreito ? .4 : .36, teto = 14 + paineis.orb.offsetHeight * escala, chao = marDa("orb") - (estreito ? 0 : 26), vao = Math.max(40, chao - teto);
    sy = Z + (sy - b) * (1 - Z) / (1 - b); rOrb = Math.min(estreito ? .085 : .12, vao / 2 / 1.3 / vis.A);
    if (!madruga) sy = lerp(sy, 1 - (teto + vao / 2) / vis.A, suave(16.2, 17.6, h));
  }
  sy -= madruga ? 0 : suave(18.9, 20, h) * .7;
  const r = lerp(estreito ? .07 : .12 - .045 * suave(7.2, 9, h) * (madruga ? 0 : 1), rOrb, orb);
  const lm = Math.min(L * .95, obra.h * mon.width / mon.height), hm = Math.min(obra.h, lm * mon.height / mon.width * (estreito ? 1.35 : 1));
  if (U) {
    if (obra.suja) { obra.suja = false; gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA, gl.RGBA, gl.UNSIGNED_BYTE, mon); }
    // Cada programa pinta só a sua metade, com folga para as ondas passarem do horizonte.
    const folga = revolto > .005 ? .12 : .004;
    U.forEach((u, n) => {
      gl.useProgram(u.p); const y0 = n ? 0 : Math.floor((Z - folga) * ceu.height), y1 = n ? Math.ceil((Z + folga) * ceu.height) : ceu.height;
      gl.scissor(0, y0, ceu.width, y1 - y0);
      gl.uniform2f(u.R, ceu.width, ceu.height); gl.uniform1f(u.T, tempo); gl.uniform1f(u.H, h * .16 + ratoV * .05); gl.uniform1f(u.N, noite); gl.uniform1f(u.M, orb);
      gl.uniform1f(u.V, madruga ? .55 : suave(15, 17.6, h)); gl.uniform1f(u.D, vozVista); gl.uniform3fv(u.C, cor); gl.uniform3f(u.A, acento[0] / 255, acento[1] / 255, acento[2] / 255); gl.uniform3f(u.S, sx, sy, r);
      gl.uniform1f(u.Z, Z); gl.uniform1f(u.G, revolto); gl.uniform1f(u.Y, tempoMar); gl.uniform1f(u.F, faseOrb); gl.uniform1f(u.L, cenaViva === "cores" ? 1.5 : cenaViva === "duvidas" ? .4 : 1); gl.uniform3f(u.W, onda.x, onda.y, onda.f);
      gl.uniform3f(u.O, clamp(obra.sobe, 0, 1.06), obra.luz, obra.a); gl.uniform4f(u.Q, .5 - ratoV * .022, obra.queda, lm * obra.zoom, hm * obra.zoom);
      gl.drawArrays(gl.TRIANGLES, 0, 3);
    });
  } else if (Math.abs(h - ceuEm) > .03 || h === hora || Math.abs(Z - zEm) > .002) {
    ceuEm = h; zEm = Z;
    const c = i => `rgb(${[0, 1, 2].map(k => Math.round(cor[i * 3 + k] * 255)).join(" ")})`;
    const fundo = `linear-gradient(${c(0)},${c(1)} ${((1 - Z) * 100).toFixed(1)}%,${c(2)} ${((1 - Z) * 100).toFixed(1)}%,${c(3)}) fixed`;
    if (fundo !== fundoEm) raiz.style.background = fundoEm = fundo;
  }
  const lado = r * vis.A * 1.62;
  raiz.classList.toggle("sem-gl", !U && !preparando);
  caixaOrb.style.opacity = suave(.75, 1, orb); caixaOrb.classList.toggle("bola", !U && !preparando);
  caixaOrb.style.transform = `translate(${sx * innerWidth - 50}px,${(1 - sy) * vis.A - 26}px) scale(${lado / 100})`;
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
let pedido = 0, antes = 0, quieto = 0, fracas = 0;
function acorda() { quieto = 0; if (!pedido && !document.hidden) { antes = 0; pedido = requestAnimationFrame(quadro); } }
let desenhou = 0;
/* Máquina fraca: menos pontos no céu, até um piso que ainda é nítido. Se baixar não acelerou, o limite é do aparelho
   (economia de bateria trava em 30 quadros): devolve a nitidez e para de mexer. */
const tempos = []; let prova = null, assentou = false;
function adapta(passou) {
  if (assentou || tempos.push(passou) < 50) return;
  const m = tempos.sort((a, b) => a - b)[25]; tempos.length = 0;
  if (prova) {
    if (m > prova.m * .87) { if (m > .05) return semCeu(); nitidez = prova.n; assentou = true; telaCheia(); }
    prova = null;
  } else if (m < .026) fracas = 0;
  else if (++fracas > 1) {
    fracas = 0;
    if (nitidez > piso) { prova = { m, n: nitidez }; nitidez = Math.max(piso, nitidez * .78); telaCheia(); } else if (m > .05) semCeu(); else assentou = true;
  }
}
function semCeu() { U = null; assentou = true; ceu.width = ceu.height = 1; ceu.style.visibility = "hidden"; }
function quadro(agoraMs) {
  pedido = -1;   // ocupado: um acorda() vindo daqui de dentro não pode abrir um segundo relógio
  const passou = antes ? (agoraMs - antes) / 1000 : .016, dt = Math.min(.05, passou); antes = agoraMs;
  const mexe = molas(dt), meta = intro.fase === 0 ? 3 : hora, dif = meta - horaVista;
  horaVista = calmo.matches || Math.abs(dif) < .0015 ? meta : horaVista + dif * (1 - Math.exp(-dt * (horaVista < 6.9 ? 1.7 : 5.5)));
  if (prog !== progReal) { prog = calmo.matches || Math.abs(progReal - prog) < .0004 ? progReal : prog + (progReal - prog) * (1 - Math.exp(-dt * 7.5)); cena(); }
  const zMeta = vis.zc[cenaViva] ?? vis.Z, sobeMar = Math.abs(zMeta - vis.Z) > .0008;
  vis.Z = calmo.matches || !sobeMar ? zMeta : vis.Z + (zMeta - vis.Z) * (1 - Math.exp(-dt * 5));
  const andando = horaVista !== meta || mexe || sobeMar;
  if (!calmo.matches) {
    // As barrinhas do app: sobem depressa, caem devagar (Ui/EqBars.cs).
    if (estado === "pilula") for (let i = 0; i < 5; i++) { const a = .3 + .7 * Math.pow(.5 + .5 * Math.sin(tempo * (3.1 + i * .9) + i * 1.7), 1.6) * (.6 + .4 * Math.sin(tempo * 1.3 + i)); nivel[i] += (a - nivel[i]) * (1 - Math.pow(a > nivel[i] ? .0004 : .07, dt)); espectro[i].style.setProperty("--a", nivel[i].toFixed(3)); }
    olhosIlha.passo(dt);
    vozVista = lerp(vozVista, voz, 1 - Math.exp(-dt * 7));
    if (estado === "orb") barras.forEach((b, i) => { const c = i < 11 ? i : 21 - i, o = .1 + (.12 + .78 * vozVista) * Math.abs(Math.sin(agoraMs / 1000 * (5 + i % 4) + i * 1.7)) * (.35 + c / 15); b.style.setProperty("--a", o.toFixed(3)); });
    if (estado === "media") { const a = Math.floor(faixa * 2); faixa += dt; if (Math.floor(faixa * 2) !== a) letra(faixa); }
    if (estado === "foco") { const a = Math.ceil(foco); foco = Math.max(0, foco - dt); const s = Math.ceil(foco); if (s !== a) { conta.textContent = `${String(Math.floor(s / 60)).padStart(2, "0")}:${String(s % 60).padStart(2, "0")}`; pinta(s); } }
    const alvoMar = cenaViva === "mixer" && !fones ? som() : 0;
    revolto += (alvoMar - revolto) * (1 - Math.exp(-dt * (alvoMar > revolto ? 2.6 : 1.6)));
    tempoMar += dt * (1 + 1.6 * revolto); faseOrb += dt * (.4 + .7 * vozVista); ratoV += (rato.x - ratoV) * (1 - Math.exp(-dt * 3.5));
    tempo += dt; onda.t += dt; onda.f *= Math.exp(-dt * 1.5);
  }
  for (let i = 0; i < 3; i++) acento[i] = calmo.matches ? acentoAlvo[i] : lerp(acento[i], acentoAlvo[i], 1 - Math.exp(-dt * 5));
  passoIntro(dt, passou); obras(dt);
  // O céu parado anda a 30 quadros; com a rolagem ou o Orb, a todos.
  const orbVivo = horaVista > 17.3 && horaVista < 19.9;
  if (andando || orbVivo || onda.f > .05 || Math.abs(obra.v) > .01 || obra.chave === "pilares" || revolto > .02 || agoraMs - desenhou > 32) {
    desenhou = agoraMs; const orb = desenhaCeu(horaVista); escreveHora(horaVista);
    if (orb > 0 && !calmo.matches) olhosOrb.passo(dt);
  }
  if (U && passou < .8 && intro.fase === 9 && agoraMs - prontoEm > 3500) adapta(passou);
  pedido = !document.hidden && (!calmo.matches || andando || quieto++ < 4) ? requestAnimationFrame(quadro) : 0;
}
/* ---------- Partida: noite e mar vazio, até o cometa bater ---------- */
monta();
if (!U && !preparando) {
  ceu.style.visibility = "hidden";
  // Sem placa de vídeo o cometa sairia arrastado: a ilha já começa no lugar.
  if (tela) { intro.fase = 9; tela.remove(); raiz.classList.remove("antes"); }
}
 vai("pilula"); mede(); mapeia(); vis.Z = vis.zc.abre; telaCheia(); if (intro.fase === 0) armaPalco(); letra(0);
rola();
if (intro.fase === 0) { horaVista = 3; if (cenaViva === "abre") viva.classList.remove("on"); } else horaVista = hora;
desenhaCeu(horaVista); escreveHora(horaVista);
(document.fonts?.load('800 100px "Funnel Display"', "A ILHA") ?? Promise.resolve()).catch(() => {}).then(() => {
  obra.nome = ""; mapeia(); if (cenaViva === "abre") vis.Z = vis.zc.abre; if (intro.fase === 0) armaPalco(); rola();
  intro.pronta = true; acorda();
});
addEventListener("scroll", rola, { passive: true });
addEventListener("resize", () => { if (!medeTela()) return; mede(); mapeia(); telaCheia(); if (intro.fase < 5) armaPalco(); rola(); posiciona(); });
document.addEventListener("visibilitychange", () => { if (document.hidden) { cancelAnimationFrame(pedido); pedido = 0; } else acorda(); });
calmo.addEventListener("change", acorda);
new ResizeObserver(() => { mapeia(); }).observe($("main"));
})();
