# Sons de ambientação

A ilha tem oito sons na página **Ambientação**: `rain`, `forest`, `cafe`, `office`, `lofi`,
`fire`, `stream`, `waves`. Sem arquivo, cada um é **sintetizado** pelo motor
(`Services/AmbienceEngine.cs`). Com arquivo, o app toca a gravação real em loop no lugar do som
sintetizado — `FileLayer.TryCreate` procura `Sounds/<id>.mp3` (ou `.wav`, `.ogg`, `.flac`, `.m4a`,
nessa ordem) na pasta do executável e em `%AppData%\TzOrbity\Sounds`.

## Como colocar uma gravação

1. Grave ou baixe um loop de 30 s a 3 min (arquivos longos só aumentam o instalador).
2. Nomeie pelo id: `Sounds/rain.mp3`, `Sounds/fire.mp3`, …
3. Rode o app — a página Ambientação já usa o arquivo, sem reiniciar nada.

O download da Freesound automatiza isso:

```bash
# chave gratuita em https://freesound.org/apiv2/apply
# salve a chave numa linha em .freesound-token (ignorado pelo git) ou exporte FREESOUND_TOKEN
python tools/fetch-sons.py --check  # confirma que a chave vale
python tools/fetch-sons.py --list   # mostra o melhor avaliado CC0 por som
python tools/fetch-sons.py --download
```

O script baixa só CC0 (uso comercial livre, sem atribuição obrigatória) e escreve
`Sounds/ATTRIBUTION.md` com origem e duração de cada arquivo — mantido por cortesia e para
rastrear de onde veio cada som.

## Ao escolher, cuide de

- **Loop sem emenda:** prefira gravações contínuas e sem fala, música ou sirene. O motor emenda
  do fim para o começo; um trecho com evento único (um trovão, uma porta) vira repetição óbvia.
- **Nível parecido:** o mixer aplica um ganho por id (`FileGain`, em `Services/AmbienceEngine.cs`),
  calibrado para ~-32 dBFS RMS com os arquivos que vieram no app. Ao trocar um som por outro de
  nível diferente, o ganho daquele id precisa ser reajustado — senão ele fica mais alto ou mais
  baixo que os outros sete.
- **Licença:** somente CC0 ou domínio público neste repositório. CC BY exige crédito visível ao
  usuário; CC BY-SA e NC não entram — o app é vendido.
