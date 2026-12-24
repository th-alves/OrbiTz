#!/usr/bin/env python3
"""
Baixa sons de ambientação da Freesound (CC0) para Sounds/<id>.mp3.

O app toca o arquivo no lugar do som sintetizado quando ele existe: `FileLayer.TryCreate`
procura `Sounds/<id>.mp3` na pasta do executável e em %AppData%\\TzOrbity\\Sounds.

A API da Freesound exige chave (freesound.org/apiv2/apply, gratuita). Ela NÃO deve entrar no
projeto: exporte no ambiente antes de rodar. Downloads da Freesound CC0 podem ser distribuídos
no app; o script escreve Sounds/ATTRIBUTION.md com origem e licença de cada arquivo.

A chave é lida de FREESOUND_TOKEN ou, se a variável não existir, do arquivo `.freesound-token`
na raiz do projeto (ignorado pelo git) — uma linha com a chave. Variável de ambiente definida em
outro terminal não chega aos scripts deste repositório, então o arquivo é o caminho confiável.

Uso:
  python tools/fetch-sons.py --check          # valida a chave
  python tools/fetch-sons.py --list
  python tools/fetch-sons.py --list --detail  # + descrição de cada candidato
  python tools/fetch-sons.py --download
  python tools/fetch-sons.py --download --only rain,fire
  python tools/fetch-sons.py --download --pick rain=584945,fire=410736
"""

import argparse
import json
import os
import sys
import urllib.parse
import urllib.request

try:  # console do Windows sai em cp1252 e derrubava a listagem em títulos acentuados
    sys.stdout.reconfigure(encoding="utf-8", errors="replace")
except Exception:
    pass

UA = "TzOrbity-ambience/1.0 (https://github.com/th-alves/TzOrbity)"
# Consultas curtas de propósito: a Freesound exige todos os termos (E lógico), e consulta longa
# devolve quase nada em CC0. O filtro de licença e duração vai no search(), não na consulta.
QUERIES = {
    "rain": "rain",
    "forest": "forest ambience",
    "cafe": "coffee shop ambience",
    "office": "office ambience",
    "lofi": "lofi beat",
    "fire": "campfire",
    "stream": "stream water",
    "waves": "ocean waves",
}
ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = os.path.join(ROOT, "Sounds")
TOKEN_FILES = [os.path.join(ROOT, ".freesound-token"), os.path.join(ROOT, ".freesound-token.txt")]


def token():
    t = os.environ.get("FREESOUND_TOKEN", "").strip()
    for path in TOKEN_FILES:
        if t or not os.path.exists(path):
            continue
        with open(path, encoding="utf-8-sig") as f:
            t = f.readline().strip()   # o Bloco de Notas salva com .txt e CRLF
    return t


def api(path, **params):
    params.setdefault("token", token())
    url = "https://freesound.org/apiv2/" + path + "?" + urllib.parse.urlencode(params)
    req = urllib.request.Request(url, headers={"User-Agent": UA})
    with urllib.request.urlopen(req, timeout=30) as r:
        return json.load(r)


def search(query, lo=15, hi=100):
    """CC0 e duração curta: loop de 15 a 100 s cabe no instalador e emenda sem repetição óbvia."""
    data = api(
        "search/text/",
        query=query,
        filter=f'license:"Creative Commons 0" duration:[{lo} TO {hi}]',
        fields="id,name,license,duration,previews,username,description",
        sort="rating_desc",   # curadoria: o melhor avaliado primeiro
        page_size=15,
    )
    out = []
    for s in data.get("results", []):
        mp3 = s.get("previews", {}).get("preview-hq-mp3", "")
        if not mp3:
            continue
        out.append({
            "id": s["id"], "title": s["name"], "url": mp3,
            "duration": s.get("duration", 0), "artist": s.get("username", "Freesound"),
            "license": "CC0", "desc": s.get("description", ""),
        })
    return out


def get_sound(sid):
    s = api(f"sounds/{sid}/", fields="id,name,license,duration,previews,username")
    mp3 = s.get("previews", {}).get("preview-hq-mp3", "")
    if not mp3:
        sys.exit(f"som {sid} sem preview mp3")
    return {"id": s["id"], "title": s["name"], "url": mp3, "duration": s.get("duration", 0),
            "artist": s.get("username", "Freesound"), "license": "CC0"}


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--check", action="store_true", help="valida a chave e sai")
    ap.add_argument("--list", action="store_true")
    ap.add_argument("--download", action="store_true")
    ap.add_argument("--only", help="ids separados por vírgula")
    ap.add_argument("--detail", action="store_true", help="mostra a descrição dos candidatos")
    ap.add_argument("--pick", help="escolhe o arquivo por id: rain=584945,fire=410736")
    ap.add_argument("--out", help="pasta de destino (padrão: Sounds)")
    args = ap.parse_args()
    if not token():
        sys.exit("Sem chave da Freesound. Crie uma em freesound.org/apiv2/apply (gratuita) e salve numa "
                 f"linha em {TOKEN_FILES[0]} (o arquivo está no .gitignore) ou em FREESOUND_TOKEN; ver Sounds/README.md.")

    if args.check:
        r = api("search/text/", query="rain", fields="id", page_size=1)
        print(f"chave OK — busca devolveu {r.get('count', 0)} resultados")
        return

    picks = {}
    for pair in (args.pick or "").split(","):
        if "=" in pair:
            k, v = pair.split("=", 1)
            picks[k.strip()] = int(v)
    ids = (args.only or ",".join(picks) or ",".join(QUERIES)).split(",")
    out_dir = args.out or OUT
    os.makedirs(out_dir, exist_ok=True)
    credits = []
    for sid in ids:
        found = [get_sound(picks[sid])] if sid in picks else search(QUERIES.get(sid, sid))
        if not found:
            print(f"{sid:8} nenhum resultado CC0")
            continue
        best = found[0]
        lic = (best["license"] or "").lower()   # a API devolve "CC0" ou o nome completo
        if "cc0" not in lic and "creative commons 0" not in lic and "publicdomain" not in lic:
            print(f"{sid:8} IGNORADO: licença {best['license']!r} não é CC0")
            continue
        print(f"{sid:8} {best['duration']:6.1f}s  {best['title'][:60]}  (id {best['id']}, {best['artist']})")
        if args.list:
            if args.detail:
                for alt in found[:5]:
                    desc = " ".join((alt.get("desc") or "").split())[:150]
                    print(f"{'':8}   {alt['duration']:6.1f}s  {alt['title'][:55]}  (id {alt['id']})")
                    if desc:
                        print(f"{'':13} “{desc}”")
            else:
                for alt in found[1:4]:
                    print(f"{'':8}   alt {alt['duration']:6.1f}s  {alt['title'][:60]}  (id {alt['id']})")
            continue
        dest = os.path.join(out_dir, sid + ".mp3")
        req = urllib.request.Request(best["url"], headers={"User-Agent": UA})
        with urllib.request.urlopen(req, timeout=120) as r, open(dest, "wb") as f:
            f.write(r.read())
        size = os.path.getsize(dest) / 1024
        print(f"{'':8} -> {dest} ({size:.0f} KB)")
        credits.append(f"- **{sid}** — [{best['title']}](https://freesound.org/s/{best['id']}/) "
                       f"por {best['artist']} — CC0 — {best['duration']:.1f} s")

    if args.download and credits and out_dir == OUT:
        with open(os.path.join(OUT, "ATTRIBUTION.md"), "w", encoding="utf-8") as f:
            f.write("# Sons de ambientação — origem e licença\n\n")
            f.write("Gravações reais tocadas no lugar dos sons sintetizados (CC0, uso comercial livre).\n\n")
            f.write("\n".join(credits) + "\n")


if __name__ == "__main__":
    main()
