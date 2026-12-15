# Phoenix Patcher

Instala o cliente Phoenix (reescrita em Rust) em qualquer instalação do Discord
já presente na máquina e remove o overlay "No Access" que bloqueia contas fora
do rollout.

## Por que isso funciona sem quebrar o launcher

O stub do Discord lê `launcher_settings.toml`, resolve `distribution` e depois
`install-state/<distribution>.toml` → `next`, e executa
`<root>\<distribution>-<versão>\<exe>`. Não há verificação de assinatura no
payload: um build Phoenix completo pode ser colocado ao lado do Electron e o
stub passa a iniciá-lo. É por isso que o patcher é um instalador de distribuição,
não um patch de binário.

O que muda por canal é só o nome: `Discord.exe`, `DiscordPTB.exe`,
`DiscordCanary.exe`, `DiscordDevelopment.exe`, mais o helper do crash handler e
o campo `channel` do `discord-packaging.json`.

## O gate de acesso

O bloqueio não é falha de autenticação. A sessão chega a `READY`, conecta no
gateway e carrega a lista de amigos — o overlay é desenhado por cima de um
cliente funcional.

A decisão fica em `discord-desktop/src/app/access_gate.rs`. A função de decisão
consulta um mapa em `[self+0xc8]` e devolve um enum:

| valor | significado |
|---|---|
| `2` | permitido |
| ímpar (1, 3, …) | bloqueado |
| `0xff` de entrada | ausente, tratado como permitido |

O caminho do root view (`0x1475fd1d3` no build 2.0.101497) é explícito:

```
cmp  dword ptr [r14 + 0x40], 2      ; user.premium_type == 2 (Nitro)
je   caminho_permitido              ; Nitro curto-circuita antes do mapa
call funcao_de_decisao
cmp  al, 2
sete dl                             ; dl = (decisão == 2)
```

Ou seja: conta com Nitro passa direto; conta sem Nitro depende do mapa, que é
preenchido pelo servidor. Fora do rollout, o mapa devolve bloqueado.

### O patch

A função de decisão recebe o prologue

```
55 56 57 53 48 83 EC 68    push rbp / rsi / rdi / rbx; sub rsp, 68h
```

e é substituída por

```
B8 02 00 00 00 C3 90 90    mov eax, 2; ret; nop; nop
```

Oito bytes, sem tocar no resto do arquivo. Todos os sete chamadores passam a
receber "permitido", então o overlay nunca é renderizado e o evento
`desktop_access_gate_blocked` nunca é emitido.

### Como o endereço é encontrado

Endereço fixo morre no próximo build. O localizador usa estrutura:

1. localiza o literal `desktop_access_gate_blocked` (uma ocorrência);
2. acha o `lea` RIP-relativo que o carrega (REX.W + opcode + ModRM com
   `mod=00, rm=101` + disp32);
3. na janela de −160/+24 bytes em volta desse `lea`, procura instruções `call`
   cujo destino comece uma função real no `.pdata`;
4. escolhe o destino chamado **duas vezes** — é a função de decisão;
5. confere o prologue antes de escrever; se não bater, aborta sem alterar nada.

Validado em `2.0.101497` (stable/development) e `2.0.101605` (canary).

### Assinatura

O patch invalida o Authenticode do executável. O check de host do Krisp continua
passando (`krisp: host is signed by Discord`), então não há perda funcional
observada. O aviso `signature hasn't been verified yet` no início do log é
corrida de inicialização e aparece igual em execuções sem patch.

## Identidade do build

Um build transplantado é o executável de outro canal renomeado no disco. O
Windows lê `FileDescription` do PE, não do nome do arquivo, então o Gerenciador
de Tarefas continua mostrando "Discord Development" num cliente Stable.

O patcher reescreve as strings dentro do `RT_VERSION`, no `.rsrc`:

| campo | development | stable |
|---|---|---|
| `FileDescription` | Discord Development | Discord |
| `ProductName` | Discord Development | Discord |
| `InternalName` | DiscordDevelopment.exe | Discord.exe |
| `OriginalFilename` | DiscordDevelopment.exe | Discord.exe |

Cada substituição é mais curta que a original e mantém o tamanho do slot, então
o diretório de recursos, os offsets das strings e o tamanho do arquivo não mudam.
Só entram valores terminados exatamente no match, o que deixa
`… Helper (Crash Handler).exe` intacto.

## Switch-back automático

O cliente pode voltar sozinho para o Electron. Quando isso acontece ele grava
`install-state\handoff.toml`:

```
from = "phoenix"
to = "app"
trigger = "access_gate_switch_back"
from_version = "2.0.101497"
settings_written = 1
```

e reescreve `launcher_settings.toml` para `distribution = "app"`. O patcher
arquiva esse arquivo como `handoff.toml.bak` em cada aplicação, para um handoff
antigo não voltar a disparar.

Com o gate neutralizado o overlay não é desenhado, então esse caminho deixa de
ser alcançável pela UI.

## Depois de uma atualização

O updater baixa um build novo para `phoenix-<versão>` e reaponta o `phoenix.toml`.
O build novo vem sem patch. O GUI lista todos os builds; use **Reaplicar bypass**
para patchá-lo. O localizador foi feito para sobreviver a essa troca.

## Interface

Janela sem moldura, arrastável pela faixa do cabeçalho, com tamanho fixo
calculado pelo monitor onde abre: 46% da largura útil (860–1240 DIP) e 80% da
altura (620–940 DIP), sempre centralizada. O layout é recalculado a partir do
tamanho do cliente, então as proporções se mantêm de 860×620 a 1240×940.

O desenho é todo em código, sem tema do sistema:

| arquivo | papel |
|---|---|
| `Ui/Theme.cs` | preto de forja (`#070709`), superfícies `#0D0D11`, um único vermelho de brasa `#E01E37` |
| `Ui/Icons.cs` | ícones traçados em grade de 24 unidades, no idioma do Font Awesome: peso único, junta redonda |
| `Ui/PhoenixMark.cs` | a marca da fênix e o selo vermelho |
| `Ui/FlatButton.cs`, `InstallList.cs`, `Widgets.cs` | botões, lista de instalações e seletor de build desenhados à mão |
| `Ui/ConfirmDialog.cs` | confirmação no mesmo tema, para não abrir um diálogo claro no meio da janela |

Nada depende de fonte externa: se o Font Awesome não estiver instalado, os
ícones continuam iguais porque são vetores.

Rótulo de botão usa GDI (`TextRenderer.DrawText`), não `Graphics.DrawString`.
Em corpo pequeno sobre preenchimento sólido é o ClearType do GDI que deixa o
texto tão nítido quanto o resto do Windows. E `App.config` liga
`DpiAwareness=PerMonitorV2` para o WinForms: sem essa seção a janela é desenhada
a 96 DPI e esticada pelo compositor em monitor com escala, que é exatamente o
que embaça a interface.

O `.ico` sai do mesmo vetor da marca:

```
PhoenixPatcher.exe --cli --icon assets\phoenix.ico
```

O csproj referencia `assets\phoenix.ico` em `<ApplicationIcon>`, então Explorer,
barra de tarefas e janela mostram a mesma fênix. Os tamanhos até 64 px são
gravados como DIB, não PNG, porque `System.Drawing` não decodifica entradas
compactadas em PNG — e é essa API que entrega o ícone para a janela.

### Logo e ícone próprios

Dois arquivos opcionais em `assets\`, ambos PNG com fundo transparente:

| arquivo | onde aparece | tamanho sugerido |
|---|---|---|
| `logo.png` | cabeçalho da janela | 512×512 ou maior, quadrado |
| `icon.png` | barra de tarefas, alt-tab, Explorer | 256×256, marca simplificada |

A busca é, nesta ordem: arquivo ao lado do exe (`assets\` e depois a raiz),
cópia embutida no build, e por último a fênix vetorial. Arquivo em disco sempre
ganha, então dá para trocar a imagem sem recompilar — basta sobrescrever
`bin\Release\net48\assets\logo.png`.

Sem `icon.png`, o `logo.png` faz o papel dele: um arquivo só já marca a janela,
a barra de tarefas e o exe. Com os dois, o `icon.png` tem precedência.

O ícone do exe no Explorer não é lido do PNG em tempo de execução — ele vai
gravado no binário. Depois de trocar a imagem, regenere:

```
PhoenixPatcher.exe --cli --icon assets\phoenix.ico
```

O comando usa `assets\icon.png` se existir, senão `assets\logo.png`, senão o
vetor. Recompile em seguida para o novo `.ico` entrar no `<ApplicationIcon>`.

Um logo detalhado como o da fênix sobrevive bem a 38 px no cabeçalho e a 256 px
no Explorer, mas em 16 px ele vira uma mancha vermelha — é para isso que serve o
`icon.png`: uma versão da marca com menos traços, pensada para tamanho pequeno.

## Uso

### GUI

1. escolha a instalação alvo na lista;
2. escolha o build de origem (qualquer `phoenix-*` detectado, ou **Browse**);
3. **Install**.

Install sempre faz as três coisas: instala, corrige a identidade e aplica o
bypass. Não há opção para desligar.

- **Revert** volta a instalação para `distribution = "app"` (Electron), com
  confirmação. Funciona com ou sem backup, em qualquer canal.
- **Reapply bypass** patcheia o build ativo sem recopiar nada.

### CLI

```
PhoenixPatcher.exe --cli --list
PhoenixPatcher.exe --cli --version
PhoenixPatcher.exe --cli --channel stable --payload "C:\...\phoenix-2.0.101497"
PhoenixPatcher.exe --cli --channel stable --payload "C:\...\Data-2.0.101497.7z"
PhoenixPatcher.exe --cli --channel canary --revert
PhoenixPatcher.exe --cli --channel canary --gate-only
PhoenixPatcher.exe --cli --locate "C:\...\phoenix-2.0.101497\Discord.exe"
PhoenixPatcher.exe --cli --icon assets\phoenix.ico
```

`--payload` aceita pasta de build ou arquivo `.7z`. `--locate` é somente leitura: mostra o RVA que
o localizador do gate encontrou e se o bypass já está aplicado, sem tocar no arquivo — é como
conferir se uma build nova ainda casa com a assinatura. `--version` imprime a versão carimbada
no csproj, a mesma que aparece no cabeçalho da janela.

Flags: `--no-bypass`, `--no-identity`, `--no-launch` desligam cada etapa; por
padrão as três são aplicadas. `--mark arquivo.png` grava só o desenho da marca,
para conferir o logo ampliado.

## Build

```
dotnet build src\PhoenixPatcher\PhoenixPatcher.csproj -c Release
```

Saída em `src\PhoenixPatcher\bin\Release\net48\PhoenixPatcher.exe`. Requer apenas o .NET SDK
(8 ou mais recente): as reference assemblies do Framework 4.8 vêm do NuGet
(`Microsoft.NETFramework.ReferenceAssemblies`), então não é preciso Visual Studio nem o developer
pack. O build é determinístico — mesmo código e mesma versão produzem o mesmo SHA-256.

`PhoenixPatcher.exe.config` é opcional. O modo por monitor vem do `app.manifest`
(`dpiAwareness = permonitorv2`), e a verificação confirma: sem o `.config` o
processo continua *per-monitor aware* e o texto segue nítido, porque o desenho é
GDI. A seção no `.config` só liga o auto-escalonamento interno do WinForms, que
este layout não usa — ele recalcula tudo a partir de `DeviceDpi`.

## Levar para outra máquina

O que o outro lado precisa, em ordem de importância:

| item | obrigatório | tamanho |
|---|---|---|
| `PhoenixPatcher.exe` | sim | 1,1 MB |
| `7zr.exe` | sim, para instalar a partir do arquivo | 589 KB |
| `Data-<versão>.7z` | sim, para instalar | 181 MB |
| .NET Framework 4.8 | sim | já presente no Win10 1903+ e no Win11 |

O executável é autossuficiente: logo, ícone e a marca vetorial vão embutidos no
binário, então `assets\` não precisa viajar junto. Também não pede admin —
o Discord mora em `%LOCALAPPDATA%` e o manifesto é `asInvoker`.

O payload é o que **não** cabe no exe. O patcher não baixa nada: ele detecta
pastas `phoenix-*` dentro de cada instalação do Discord (`PhoenixInstaller.Detect`)
e também um `Data*.7z` ao lado do próprio executável.

### O payload em 7z

`tools\make-dist.ps1` monta o pacote de envio:

```
powershell -ExecutionPolicy Bypass -File tools\make-dist.ps1
```

Saída em `dist\`:

```
PhoenixPatcher.exe               1,1 MB
7zr.exe                          589 KB
Data-2.0.101497.7z               182 MB
PhoenixPatcher.0.1.zip           184 MB   <- um arquivo só para enviar
```

O `PhoenixPatcher.<versão>.zip` contém os outros três, sem pasta raiz: extrair deixa tudo
lado a lado, que é o layout que o patcher espera. Se preferir, mande os três
soltos — o resultado é o mesmo. O nome carrega a versão do **patcher** (o `<Version>` do
csproj); a versão do **payload** vai no nome do `Data-*.7z`.

`-Payload` aceita pasta de build ou um `Data-*.7z` já pronto. Se o arquivo daquela versão já
existe em `dist\`, ele é reaproveitado: reconstruir depois de uma mudança de código leva
segundos em vez de seis minutos. `-ForcePayload` recomprime. `-ExeOnly` gera só o zip pequeno
(`PhoenixPatcher.<versão>-exe.zip`, exe + `7zr`), para quem já tem o payload — útil em máquina
sem Phoenix nenhum.

`tools\release.ps1` fecha o ciclo: exige árvore limpa e tag inexistente, confere se o exe
reporta a versão sendo publicada, chama o `make-dist` e sobe os dois zips como release no
GitHub com `gh release create`. A tag é `v<versão>`.

O `Data-<versão>.7z` é LZMA2 com AES-256 e cabeçalho criptografado (`-mhe=on`),
então sem a senha o `7z` nem lista os nomes dos arquivos. A senha está compilada
dentro do patcher. Isso é obfuscação, não segredo: quem abrir o binário num
editor hexadecimal recupera a senha. O que ela entrega é o formato menor e o
payload fora do alcance de um duplo clique.

O `7zr.exe` viaja ao lado do exe em vez de embutido de propósito. Escrever um
executável no disco a partir do binário e iniciá-lo é exatamente o padrão que
heurística de antivírus chama de dropper.

Ao instalar, o patcher descompacta direto na raiz do canal, numa pasta
`phoenix-extracting-*`, e renomeia para `phoenix-<versão>` no fim — os 676 MB são
escritos uma vez só. Quando a pasta de destino já existe (o nome do arquivo
carrega a versão), nada é descompactado e o build existente é reaproveitado.

| formato | tamanho | escrever | ler de volta |
|---|---|---|---|
| pasta crua | 676 MB | cópia | — |
| zip (Deflate) | 268 MB | 30 s | 5 s |
| 7z LZMA2 + AES-256 | 181 MB | 110 s | 13 s |

Uma pasta `Data` ou um `Data*.7z` ao lado do exe entram no seletor como
`2.0.101497 · bundled` e **vencem** o build que já está instalado na máquina: o
payload que viajou é o que foi testado por quem enviou. Quem recebe não precisa
de Browse nem de saber o que é payload: extrai, abre, escolhe o canal, instala.
Escolher outro build no seletor continua funcionando e essa escolha é respeitada
até o próximo Refresh.

O corte de arquivos não compensa, e o teste mostra por quê:

| removido | MB | efeito |
|---|---|---|
| `discord_media_core.dll` | 83 | voz, vídeo e áudio desligam (`voice and video are off`) |
| `modules\discord_clips-0` | 33 | Clips some |
| `krisp-*.kef` | 25 | já desativado: o patch invalida a assinatura, então o Krisp não liga de qualquer forma |
| `DiscordHook*` | 7 | overlay em jogo some |

O `Discord.exe` sozinho são 510 MB — 75% da pasta, e não há o que cortar ali.
Cortar todo o resto economizaria 12% ao custo de voz. O ganho vem da compressão:
o exe cai para 184 MB sozinho, o zip fecha em 268 MB e o 7z em 181 MB.

O payload que viaja pode ser um build já patchado — a locação do gate é
estrutural (âncora → `lea` → função em `.pdata`) e sobrevive ao patch, então o
patcher reconhece e reporta `bypass already applied` em vez de falhar.

## Arquivos que o patcher escreve

| caminho | conteúdo |
|---|---|
| `<root>\phoenix-<versão>\` | cópia do payload, renomeada para o canal |
| `<root>\launcher_settings.toml` | `distribution = "phoenix"` |
| `<root>\install-state\phoenix.toml` | `next = "<versão>"` |
| `<root>\phoenix-patch-backup\manifest.json` | canal, versão, bytes originais do gate |
| `<root>\phoenix-patch-backup\launcher_settings.toml` | estado anterior, cópia |
| `<root>\install-state\handoff.toml.bak` | handoff arquivado |

## Limites conhecidos

- O patch é por build. Um update troca o executável e o bypass se perde até
  **Reaplicar bypass**.
- Mods do Electron (`app.asar`) não valem no Phoenix; o Phoenix ignora o arquivo.
- O helper do crash handler é copiado, não re-assinado.
