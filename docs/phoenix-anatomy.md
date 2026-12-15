# Phoenix — anatomia do build e viabilidade de distribuição

Data: 14/12/2026
Alvo de estudo: `%LOCALAPPDATA%\DiscordDevelopment\phoenix-2.0.101497`
Alvo de teste: `%LOCALAPPDATA%\DiscordCanary` (build 2.0.101396 substituído por 2.0.101497)

---

## 1. Veredito

O projeto é viável, e não é um *patcher* no sentido de modificar binário. É um **instalador de
distribuição**. Nenhum byte assinado precisa ser alterado: os arquivos do Phoenix são copiados
íntegros, o Authenticode continua válido, e a troca de canal é feita em dois arquivos de texto
(`launcher_settings.toml` e `discord-packaging.json`) que não são assinados.

Testado e confirmado: o build de **Development 2.0.101497** roda dentro da instalação do
**Canary**, iniciado pelo launcher original do Canary, assinado, logado, com voz e clips ativos.

---

## 2. Como o launcher escolhe o que executar

Todo instalador do Discord no Windows é uma árvore com um stub de 677.304 bytes na raiz:

```
%LOCALAPPDATA%\DiscordCanary\
├─ DiscordCanary.exe          <- launcher (677.304 B, PE64 Rust, assinado)
├─ Update.exe                 <- Squirrel legado (1.526.504 B)
├─ updater_bootstrap.exe      <- baixa e aplica updates
├─ installer.db               <- SQLite do updater
├─ launcher_settings.toml     <- qual distribuição usar
├─ install-state\
│  ├─ app.toml                <- next = "1.0.1425"
│  └─ phoenix.toml            <- next = "2.0.101396"
├─ app-1.0.1425\              <- cliente Electron (236 MB de exe)
└─ phoenix-2.0.101396\        <- cliente Phoenix (532 MB de exe)
```

O stub da raiz carrega um `launcher.conf` embutido na seção `.rsrc`, em texto puro:

```
channel = "canary"
executable = "DiscordCanary.exe"
version = "0.1.3"
```

Development difere apenas nesses dois campos — mesmo tamanho de arquivo, hash diferente:

```
channel = "development"
executable = "DiscordDevelopment.exe"
version = "0.1.3"
```

### Algoritmo de seleção

Reconstruído a partir das strings de `discord-desktop-updater/src/launcher_settings.rs` e
`install_state.rs` presentes no stub:

1. Lê o `launcher.conf` embutido → canal e nome do executável.
2. Lê `launcher_settings.toml`, campo `distribution` (aceita `--distribution=<x>` na linha de comando).
   Valor inválido ou ausente → cai para `app`.
3. Lê `install-state\<distribution>.toml`, campo `next` → versão.
4. Sem ponteiro → varre diretório procurando `phoenix-*` / `app-*`; sem nada → varre `RELEASES`.
5. Executa `<install>\<distribution>-<versão>\<executable>`.
6. Exporta para o filho:
   - `discord-launcher-capability-version=2`
   - `DISCORD_LAUNCHER_INVOKED_AT_MS`
   - `DISCORD_LAUNCHER_PATH`

O log confirma, linha por linha:

```
selected C:\Users\zuvis\AppData\Local\DiscordCanary\phoenix-2.0.101497 from install-state: no legacy pointer
```

---

## 3. O que é o Phoenix

Cliente desktop reescrito em Rust. Uma única imagem PE64, assinada por `CN=Discord Inc.`, com
símbolos de build preservados:

```
FileVersion     2.0.101497
FileDescription Discord Development
ProductName     Discord Development
SHA-256         3D96140A601AB23327C3717AAC393F8CFC13A17E523C242649F02A9A2956D407
```

Seções:

```
.text   vsize 0x13080176  (319 MB de código)
.rdata  vsize 0x0B57516C  (190 MB de dados somente leitura — assets web embutidos)
.pdata  vsize 0x01583A6C
.reloc  vsize 0x0014B404
```

O binário é **agnóstico de canal**. A tabela de produtos está no mesmo arquivo:

```
Discord  DiscordPTB  DiscordCanary  DiscordDevelopment
discordptb  canary  development
```

O canal vem do `discord-packaging.json` da pasta do build:

```json
{"channel":"canary","runtime_executable":"DiscordCanary.exe", ...}
```

Confirmado em execução — com o JSON reescrito para `canary`, o cliente reporta:

```
crash reports on: {"environment":"canary",
 "release":"discord-desktop-phoenix@0.1.0-dev.20261211181015.2026-12-11.g5d078b9+integrated"}
```

### Conteúdo da pasta de distribuição

26 arquivos, 708.500.622 bytes:

| Arquivo | Tamanho | Função |
|---|---|---|
| `DiscordCanary.exe` | 534.979.000 | cliente Phoenix |
| `discord_media_core.dll` | 87.055.288 | engine de mídia |
| `discord_media.exe` | 1.957.304 | sidecar de mídia |
| `DiscordHook64.dll` / `DiscordHook.dll` | 2.448.312 / 2.085.304 | overlay/hook em jogos |
| `DiscordHookHelper*.exe` | 607.160 / 509.880 | host do hook |
| `DiscordSystemHelper.exe` | 2.247.552 | utilitário de sistema |
| `*Helper (Crash Handler).exe` | 8.071.096 | crash handler |
| `krisp-*.kef` | 30.780.871 total | modelos de supressão de ruído |
| `video-codec-probe.exe` | 4.321.208 | sonda de codec |
| `discord_wer.dll` | 228.792 | Windows Error Reporting |
| `app.ico` | 285.478 | ícone |
| `discord-packaging.json` | 1.430 | canal + executável + hashes preservados |
| `ThirdPartyNotices.html` | 1.534.685 | licenças |
| `modules/discord_clips-0/` | 35.327.848 | recorder de clips (ONNX runtime) |

O `discord-packaging.json` traz um mapa `preserved` com SHA-256 de arquivos que o updater não
substitui (`DiscordSystemHelper.exe`, as DLLs do clips). O updater verifica Authenticode do build
estagiado antes de aplicar — em runtime, não verifica nada.

### Raiz de dados

| Versão | Caminho |
|---|---|
| 2.0.101086 / 2.0.101396 | `%LOCALAPPDATA%\<Nome>\phoenix\` |
| 2.0.101497 | `%LOCALAPPDATA%\<Nome>-PhoenixData\` |

O build novo migra a raiz antiga sozinho e apaga a anterior. O sufixo `-PhoenixData` está
literal no binário, junto de `roaming-moved`.

### Canal de update próprio

O Phoenix não segue o update do host. Ele carrega o próprio track:

| Versão | Build | `update_channel` |
|---|---|---|
| 2.0.101086 | `f132411` 2026-12-08 | `release/phoenix_desktop` |
| 2.0.101396 | `22b89a7` 2026-12-10 | `release/phoenix_desktop` |
| 2.0.101497 | `5d078b9` 2026-12-11 | `release/phoenix_desktop/stable` |

Consequência para o patcher: depois de instalado, o cliente se atualiza sozinho pelo feed do
Phoenix, independente do canal da instalação. O patcher entrega uma vez e sai do caminho.

### Efeitos colaterais que ele mesmo aplica

- Reescreve `DisplayVersion` da entrada de desinstalação para a versão Phoenix
  (verificado: `Discord Canary` passou de `1.0.1425` para `2.0.101497`).
- Registra `discord://` apontando para o launcher com `launcher: true`.
- Cria atalhos `Discord Phoenix (.lnk)`.

---

## 4. Teste executado

### Passo 1 — Canary com o próprio Phoenix (2.0.101396)

```
launcher_settings.toml → distribution = "phoenix"
launch: DiscordCanary.exe (stub da raiz)
```

Resultado: processo `DiscordCanary.exe` a partir de `phoenix-2.0.101396\`, janela ativa,
275 MB RSS, `boot-state` version 2.0.101396.

### Passo 2 — transplante do build de Development (2.0.101497)

```
robocopy phoenix-2.0.101497 → DiscordCanary\phoenix-2.0.101497   (708 MB, 26 arquivos)
ren  DiscordDevelopment.exe → DiscordCanary.exe
ren  "Discord Development Helper (Crash Handler).exe" → "Discord Canary Helper (Crash Handler).exe"
edit discord-packaging.json: channel=canary, runtime_executable=DiscordCanary.exe, helpers renomeados
write install-state\phoenix.toml: next = "2.0.101497"
launch: DiscordCanary.exe (stub da raiz, intocado)
```

Resultado:

```
processo   DiscordCanary.exe  C:\...\DiscordCanary\phoenix-2.0.101497\DiscordCanary.exe
janela     Amigos - Discord
memória    233 MB (Electron: 427 MB)
boot-state {"schema":1,"version":"2.0.101497","attempts":1,...}
log        startup: fully loaded at 4008 ms (signed in, friends)
log        crash reports on: {"environment":"canary"}
log        child process: Discord Canary Helper (Crash Handler).exe
log        media engine: krisp controls ...
log        uninstall entry version: updated
```

Sessão preservada (login e servidores mantidos), voz inicializada, clips com recorder ativo,
overlay hook instalado. Único erro no log: `amd_ags_x64.dll` ausente (sonda de driver AMD — não
existe em máquina sem GPU AMD).

### Estado atual da máquina

| Item | Estado |
|---|---|
| `DiscordCanary` | Phoenix 2.0.101497, rodando |
| `phoenix-2.0.101396` | preservado como fallback (531 MB) |
| `app-1.0.1425` | Electron intacto |
| `DiscordDevelopment` | Phoenix 2.0.101497, rodando |
| Backup da config | `backups\canary-config-20261214\` |

Reverter Canary para Electron:

```powershell
[IO.File]::WriteAllText("$env:LOCALAPPDATA\DiscordCanary\launcher_settings.toml",
  "distribution = `"app`"`n")
```

---

## 5. O que o patcher precisa fazer

### Detecção

Varrer `%LOCALAPPDATA%` por `Discord`, `DiscordPTB`, `DiscordCanary`, `DiscordDevelopment`.
Uma instalação é válida quando existe a tríade `Discord<Canal>.exe` + `Update.exe` + `install-state\`.

Gate de capacidade — o stub precisa conhecer distribuição `phoenix`. Teste barato e definitivo:
procurar as strings `phoenix` e `--distribution=` nos 677 KB do stub. Launchers anteriores à
migração do updater novo não têm.

### Aplicação

1. Encerrar todo processo cujo `ExecutablePath` esteja sob a raiz da instalação
   (`DiscordCanary.exe`, helper de crash, `discord_clips.exe`, `DiscordSystemHelper.exe`,
   `DiscordHookHelper*.exe`). Esperar 8 s, depois terminar à força.
2. Copiar payload para `<raiz>\phoenix-<versão>\`.
3. Renomear `<produto> Development/Canary/PTB/stable` conforme o canal do alvo e reescrever
   `discord-packaging.json` (`channel`, `runtime_executable`, `helpers[].path`, `ProductName`,
   `FileDescription`).
4. Gravar `install-state\phoenix.toml` → `next = "<versão>"`.
5. Gravar `launcher_settings.toml` → `distribution = "phoenix"`.
6. Executar `Discord<Canal>.exe` da raiz.

### Backup e rollback

Antes de escrever: copiar `launcher_settings.toml` e `install-state\phoenix.toml` para
`<raiz>\phoenix-patch-backup\`, junto de um `manifest.json` com versão instalada, hash do payload
e timestamp. Rollback restaura os dois arquivos e, opcionalmente, apaga a pasta do payload.

### Payload

708 MB por canal. Como o binário é o mesmo em todos os canais, **um payload serve os quatro** —
só o nome do executável e o JSON mudam. Empacotar comprimido (zstd) reduz para algo entre
250 e 400 MB; o exe comprime mal porque 190 MB já são dados comprimidos embutidos.

---

## 6. Riscos

| # | Risco | Evidência | Mitigação |
|---|---|---|---|
| R1 | Launcher antigo rejeita `distribution = "phoenix"` | string `invalid distribution` | gate de detecção: exigir `phoenix` + `--distribution=` no stub |
| R2 | Fallback automático após N falhas de boot | `phoenix_retry` no schema de `launcher_settings`; Canary tinha `attempts:4` e `distribution = "app"` | patcher verifica boot; em falha, restaura `app` |
| R3 | Canais `stable`/`ptb` pouco testados | Phoenix validado em stable (2.0.101497, gate removido) e canary/development; PTB não | testar em PTB antes de publicar; o binário declara os quatro produtos |
| R4 | Updater do Phoenix apaga builds antigos | `updater: the engine deleted older builds` | não depender da pasta antiga como fallback permanente |
| R5 | Plugins Vencord não acompanham | `app.asar` do Electron é stub que faz `require("...\Vencord\dist\patcher.js")`; Phoenix não usa asar | documentar: Phoenix não carrega mods de asar |
| R6 | `DisplayVersion` na desinstalação muda para 2.0.x | `uninstall entry version: updated` | esperado; rollback não reverte |
| R7 | Build 2.0.101497 declarado `+integrated` (build de integração) | `release=discord-desktop-phoenix@0.1.0-dev...g5d078b9+integrated` | distribuir como experimental, não como release |

---

## 7. Stack recomendada para o patcher

C# com WinForms sobre .NET Framework 4.8 — presente em toda instalação Windows 10/11, gera um
executável único de poucas centenas de KB, sem runtime adicional, sem PyInstaller (que dispara
falso positivo de antivírus com frequência). O payload viaja ao lado do executável em `payload\`.

Alternativas descartadas:

- Rust + Tauri: 708 MB de payload já é o problema; não vale carregar WebView2.
- Python + PyInstaller: binário de 15–30 MB, heurística de AV ruim, desnecessário para uma UI
  de três telas.

---

## 8. O gate de acesso

A conta fora do rollout não falha na autenticação: a sessão chega a `READY`, conecta no gateway
e carrega amigos. O bloqueio é um overlay desenhado por `discord-desktop/src/app/access_gate.rs`.

A decisão é um lookup em mapa (`[self+0xc8]`) que devolve `2` = permitido ou ímpar = bloqueado.
`user.premium_type == 2` (Nitro) curto-circuita antes do lookup. O patch de oito bytes na entrada
da função de decisão (`B8 02 00 00 00 C3 90 90`) força "permitido" em todos os chamadores.

O endereço é encontrado por estrutura, não por VA: literal `desktop_access_gate_blocked` → `lea`
RIP-relativo → a função que envolve esse `lea` → dentro dela, o `call` cujo retorno é comparado
com `2`.

A assinatura que importa é semântica, não posicional. Existem dois getters vizinhos que devolvem
a mesma decisão: um devolve **ponteiro** e o chamador lê `[rax+0x40]`; o outro devolve o enum
**por valor em `al`** e o chamador faz `cmp al, 2`. O patch `B8 02 00 00 00 C3 90 90` só é válido
no segundo — no primeiro ele produziria `rax = 2` e o `[rax+0x40]` seguinte estouraria em `0x42`.

Em 2.0.101497 e 2.0.101605 o `cmp al, 2` está imediatamente depois do `call`. Em 2.0.101304 e
2.0.101321 o compilador moveu essa comparação para um helper de 32 bytes, e o `call` no corpo
principal passou a ser seguido de `test al, 1`. Por isso a regra antiga ("chamada duas vezes na
janela") deixou de achar a função nessas builds: agora o localizador procura a comparação com `2`
no corpo que envolve o `lea` e, se não achar, um nível abaixo, nos helpers chamados dali.

Validado em 2.0.101321, 101396, 101497, 101605, 101618, 101661, 101675, 101686 e 101700. Em 101497 - a build
patchada e verificada ao vivo — a regra nova aponta para o mesmo RVA que a antiga (`0x757ce62`).

O cliente também sabe voltar sozinho para o Electron: grava `install-state\handoff.toml` com
`trigger = "access_gate_switch_back"` e reescreve `launcher_settings.toml` para `app`. Com o
gate neutralizado esse caminho não é alcançável pela UI.

Detalhamento, patch e operação: [`phoenix-patcher.md`](phoenix-patcher.md).
