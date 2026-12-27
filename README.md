# Viral X Remoto

**Acesso remoto de graça, sem limite de tempo e sem mensalidade.** Você vê e controla outro
computador pela internet usando só um **ID** e uma **senha**, como no AnyDesk — mas o servidor
é seu, roda no plano gratuito da Cloudflare, e o código inteiro é aberto aqui.

Foi feito para suporte: a pessoa abre um programa pequeno no computador dela, te passa o ID e a
senha, e você atende pelo navegador. Tem câmera, microfone e bate-papo (sempre com a permissão
de quem está do outro lado) e um modo de **controle total** para clicar em janelas de
administrador do Windows.

> Criado pelo **Professor Fagner**, com a intenção de entregar um projeto **útil para todo
> mundo e sem custo**. É de código aberto: pode usar, estudar, mudar e melhorar.
> Não tem vínculo com o AnyDesk nem com nenhuma outra empresa.

---

## Índice

- [Como funciona (visão geral)](#como-funciona-visão-geral)
- [O que tem em cada pasta](#o-que-tem-em-cada-pasta)
- [Passo a passo para montar o seu](#passo-a-passo-para-montar-o-seu)
- [No dia a dia](#no-dia-a-dia)
- [Câmera, microfone e bate-papo](#câmera-microfone-e-bate-papo)
- [Controle total (janelas de administrador e tela de bloqueio)](#controle-total)
- [Recursos](#recursos)
- [Como foi construído (o processo)](#como-foi-construído-o-processo)
- [Por dentro do código](#por-dentro-do-código)
- [O que dá para adaptar](#o-que-dá-para-adaptar)
- [O que não dá (e por quê)](#o-que-não-dá-e-por-quê)
- [Como contribuir](#como-contribuir)
- [Limites e avisos](#limites-e-avisos)
- [Privacidade e segurança](#privacidade-e-segurança)
- [Créditos](#créditos)
- [Licença](#licença)

---

## Como funciona (visão geral)

São três peças conversando por um servidor central:

```
  Computador atendido              Servidor (Cloudflare)              Você (atendente)
  -------------------              ---------------------              ----------------
  ViralXRemoto.exe   <--WebSocket-->   Worker + Durable Object   <--WebSocket-->  Navegador (painel)
   (manda a tela,                       (liga os dois lados           (vê a tela, move o mouse,
    recebe mouse/teclado)                pelo mesmo ID)                digita, conversa)
```

- O **servidor** é um [Cloudflare Worker](https://developers.cloudflare.com/workers/) com um
  **Durable Object**, que mantém a ligação aberta entre os dois lados (WebSocket com hibernação,
  então não gasta à toa).
- O **ID** de cada máquina nasce de um segredo aleatório gravado nela (SHA-256 → 9 dígitos). Ele
  não muda quando o programa reabre.
- Para entrar no painel você também precisa de uma **chave do painel** (um segredo só seu,
  guardado na Cloudflare), para ninguém de fora usar o seu servidor.
- A **tela** vai só com os pedacinhos que mudaram (retângulos de 64px, em JPEG), com controle de
  fluxo para ficar fluido mesmo na internet comum.

---

## O que tem em cada pasta

| Parte | O que é |
|---|---|
| `cloudflare/worker.js` | O servidor: liga os dois lados pelo mesmo ID. |
| `cloudflare/public/index.html` | O seu **painel** (onde você atende, no navegador). |
| `cloudflare/public/suporte.html` | A página de **download** para mandar para a pessoa. |
| `cloudflare/public/camera.html` | Página que a pessoa abre para ligar a câmera/microfone dela. |
| `cloudflare/wrangler.jsonc` | Configuração da publicação na Cloudflare. |
| `app/*.cs` | O programa em C# que a pessoa abre no computador atendido. |
| `GERAR-APP.ps1` | Monta o `ViralXRemoto.exe` apontando para o **seu** endereço. |
| `botao-do-site.html` | Trecho pronto do botão "Suporte remoto" para colar no seu site. |

### O app (pasta `app/`)

| Arquivo | Para que serve |
|---|---|
| `App.cs` | Programa principal: janela, ID/senha, conexão, captura da tela, mouse e teclado. |
| `Input.cs` | Envia mouse e teclado para o Windows e segue a "mesa" ativa (normal, bloqueio, UAC). |
| `Presence.cs` | A janela de atendimento no PC atendido: câmera, microfone, bate-papo e "Liberar controle total". |
| `Service.cs` | O serviço do Windows que dá o **controle total** (roda como sistema, mesmo na tela de login). |

É em C# e compila com o compilador que **já vem no Windows** (`csc.exe` do .NET Framework) —
não precisa instalar nada para gerar o programa.

---

## Passo a passo para montar o seu

Precisa só do [Node.js](https://nodejs.org) instalado (para publicar na Cloudflare) e de uma
conta gratuita na [Cloudflare](https://dash.cloudflare.com/sign-up).

Dentro da pasta `cloudflare`:

**1. Entrar na sua conta Cloudflare** (abre o navegador; clique em **Allow**):

```powershell
npx wrangler@4 login
```

**2. Publicar o servidor.** No fim ele mostra o endereço, algo como
`https://viralx-remoto.SEUNOME.workers.dev`:

```powershell
npx wrangler@4 deploy
```

**3. Criar a chave do painel** (longa, só sua, 12 caracteres ou mais — é o que protege o seu
painel):

```powershell
npx wrangler@4 secret put CHAVE_PAINEL
```

**4. Gerar o app** apontando para o endereço do passo 2 (volte para a pasta `viralx-remoto`) e
publicar de novo para o programa ficar disponível para baixar:

```powershell
powershell -ExecutionPolicy Bypass -File .\GERAR-APP.ps1 -Servidor https://viralx-remoto.SEUNOME.workers.dev
cd cloudflare
npx wrangler@4 deploy
```

**5. No seu site**, coloque um botão apontando para
`https://viralx-remoto.SEUNOME.workers.dev/suporte` (tem um trecho pronto em `botao-do-site.html`).

---

## No dia a dia

1. Mande para a pessoa o link do seu site ou o link `/suporte`.
2. Ela baixa, abre o arquivo e te passa o **ID** e a **senha** que aparecem na tela.
3. Você abre o seu endereço (o painel), digita o ID, a senha e a sua **chave do painel**.
4. Ela clica em **Permitir**. Pronto, você está vendo e controlando.

Para o **seu próprio PC** (atender sem ninguém na frente): abra o app nele, clique em
**Permitir acesso sem ninguém presente**, crie uma senha fixa e marque **Abrir junto com o Windows**.

---

## Câmera, microfone e bate-papo

- No painel, câmera e microfone são **opcionais** e vêm desmarcados.
- No computador atendido, a pessoa é quem marca se aceita **mostrar a câmera** e se aceita
  **deixar ouvir o microfone**. Nada liga sozinho.
- A câmera/microfone só ligam quando a **própria pessoa** clica para ligar, na janela dela ou na
  página `/camera`. Não dá para ligar a câmera dela de fora — e isso é de propósito.
- O **bate-papo** funciona para os dois lados, pelo painel e pela janela de atendimento.

---

## Controle total

Por padrão o programa controla só a área de trabalho comum. Para clicar em **janelas de
administrador (UAC)** e na **tela de bloqueio/login**, instale o serviço de controle total no
computador atendido:

1. No app, clique em **Instalar acesso total neste computador** e confirme no Windows.
2. O serviço roda como sistema e passa a enxergar essas telas.

> **Sobre o UAC:** a janela de autorização do Windows aparece, por padrão, numa "tela segura"
> isolada, que **nenhum** programa externo consegue clicar — é uma proteção do próprio Windows.
> Para conseguir clicar nela de longe, **você** decide baixar um nível no ajuste do Windows
> (busque por **UAC** → *Alterar configurações de Controle de Conta de Usuário* → desça a barra
> um nível). Essa escolha é sua e é feita por você no Windows; o programa **não** mexe nessa
> configuração sozinho.

---

## Recursos

- Acesso por **ID + senha**, sem cadastro e sem limite de tempo.
- **Painel protegido** por uma chave só sua.
- Tela fluida (só o que muda, em pedacinhos, com controle de fluxo).
- **Câmera, microfone e bate-papo**, sempre com permissão de quem está do outro lado.
- **Som do computador atendido** (ouça o áudio do PC de lá), com a permissão da pessoa.
- **Controle total** opcional (administrador, tela de login) via serviço do Windows.
- Acesso **sem ninguém presente** com senha fixa e início junto com o Windows.
- Envio de arquivos para o computador atendido (até 200 MB).
- Roda no **plano gratuito** da Cloudflare.

---

## Como foi construído (o processo)

O projeto nasceu de uma ideia simples: **ter um acesso remoto próprio**, com a cara do site
[oplanoviralx.com](https://oplanoviralx.com), sem mensalidade e sem aquele limite de tempo das
versões gratuitas dos programas prontos. A construção foi em etapas, cada uma resolvendo um
problema de verdade:

1. **O servidor que liga os dois lados.** Em vez de um servidor caro ligado o dia todo, usamos um
   **Cloudflare Worker** com um **Durable Object**. Ele fica "dormindo" e só acorda quando alguém
   conecta (WebSocket com hibernação), então cabe no **plano gratuito**. É ele que junta o
   computador atendido e o painel pelo mesmo **ID**.

2. **O painel no navegador.** Para você atender sem instalar nada, o painel é uma página web
   (`index.html`) servida pela própria Cloudflare. Abre em qualquer navegador.

3. **O programa do lado atendido.** A pessoa precisa de algo leve e fácil. Fizemos um programa
   **Windows em C#**, compilado com o compilador que **já vem no Windows** (`csc.exe`) — sem
   instalar nada para gerar o `.exe`. Ele mostra a tela e recebe mouse e teclado.

4. **ID e senha, como no AnyDesk.** Cada máquina ganha um **ID fixo** (nasce de um segredo
   aleatório gravado nela, passado por SHA-256 e reduzido a 9 dígitos) e uma **senha**. Para
   entrar no painel ainda tem a **chave do painel**, que é só sua.

5. **Deixar rápido.** No começo a tela ia inteira a cada quadro e ficava lento. Passamos a mandar
   **só os pedacinhos que mudaram** (retângulos de 64px, juntados e enviados em JPEG) e a controlar
   o fluxo (vários quadros "em voo" sem travar). Ficou fluido mesmo na internet comum.

6. **Ver, ouvir e conversar — sempre com permissão.** Adicionamos **câmera, microfone e
   bate-papo**. Regra de ouro: **nada liga sem a pessoa do outro lado permitir**. Ela é quem marca
   se mostra a câmera e se deixa ouvir, na janela dela ou na página `/camera`.

7. **Controle total.** Para clicar em janelas de administrador (UAC) e na tela de bloqueio,
   criamos um **serviço do Windows** que roda como sistema e "segue" a mesa ativa (normal, bloqueio,
   UAC). A tela segura do UAC continua protegida pelo Windows: só é alcançável se o **dono do PC**
   escolher baixar um nível no ajuste do UAC (o programa nunca mexe nisso sozinho).

---

## Por dentro do código

Para quem quer mexer, o caminho das pedras:

| Onde | O que faz |
|---|---|
| `cloudflare/worker.js` | Recebe as conexões em `/computador`, `/painel` e `/convidado` e liga quem tem o mesmo ID. O **Durable Object** `Central` guarda o par e repassa as mensagens. |
| `cloudflare/public/index.html` | O painel: abre o WebSocket `/painel`, desenha a tela num `<canvas>`, manda mouse/teclado, mostra câmera/microfone e o bate-papo. |
| `cloudflare/public/camera.html` | Página que a pessoa abre para ligar a câmera/microfone dela (entra por `/convidado` com o ID e um token). |
| `app/App.cs` | Programa principal: janela, ID/senha, conexão, **captura da tela** (thread de vídeo) e a **fila de mouse/teclado** (thread de input). |
| `app/Input.cs` | Envia mouse e teclado (`SendInput`) e segue a "mesa" ativa do Windows (`Desktop.Follow`). |
| `app/Presence.cs` | A janela de atendimento no PC atendido: câmera, microfone, bate-papo e "Liberar controle total". |
| `app/Service.cs` | O serviço do Windows que dá o controle total (roda como SYSTEM e abre um "trabalhador" na sessão ativa). |
| `GERAR-APP.ps1` | Compila os `.cs` e grava **o seu endereço** dentro do `.exe`. |

Ideias de como a tela trafega: cada envio tem um cabeçalho de 8 bytes (posição x, y e o tamanho
total da tela) seguido do pedaço em JPEG. O painel desenha só aquele retângulo por cima do que já
estava. O mouse e o teclado entram numa fila e são aplicados um a um, sempre na mesa que está na
frente naquele instante.

---

## O que dá para adaptar

Este projeto é um ponto de partida. Dá para mudar bastante coisa:

- **A marca e o visual:** cores, logo, textos e nome são seus. Mexa no `index.html`, no
  `suporte.html` e nos textos do app.
- **Outro servidor:** não precisa ser a Cloudflare. Qualquer servidor que aceite **WebSocket** e
  repasse as mensagens entre os dois lados serve; o `worker.js` mostra a lógica que precisa existir.
- **A qualidade/velocidade:** o tamanho dos retângulos, a compressão do JPEG e o número de quadros
  "em voo" são ajustáveis para equilibrar nitidez e fluidez.
- **Idioma:** traduzir as telas e mensagens.
- **Novos recursos:** transferência de arquivos nos dois sentidos, gravação da sessão, lista de
  máquinas salvas, versão para outros sistemas, etc.

---

## O que não dá (e por quê)

Alguns limites são de propósito, por **segurança e privacidade** — e esses a gente pede para
manter em qualquer contribuição:

- **Ligar a câmera/microfone da pessoa sem ela permitir: não.** Só a própria pessoa no computador
  atendido liga a câmera/microfone dela. Isso é uma linha que o projeto **não** cruza.
- **Clicar na tela segura do UAC sozinho: não.** Essa tela é isolada pelo próprio Windows. Só fica
  acessível se o **dono do PC** decidir baixar um nível no ajuste do UAC — o programa nunca muda
  essa configuração por conta própria.
- **Sem assinatura digital:** o `.exe` é feito em casa, então Windows/antivírus podem avisar.
- **Plano gratuito da Cloudflare:** tem teto diário de uso (veja abaixo).
- **Só Windows, por enquanto:** o app é WinForms. Outros sistemas seriam um novo trabalho.
- **Não busca arquivos do PC atendido** (ainda — é uma boa ideia de contribuição). O som do PC
  atendido já dá para ouvir (com a permissão da pessoa).

---

## Como contribuir

Toda ajuda é bem-vinda — código, tradução, documentação, testes ou ideias. Em resumo:

1. Dê um **fork** do repositório na sua conta.
2. Crie um **branch** com a sua mudança.
3. Abra um **Pull Request** explicando o que mudou e por quê.

Para rodar e testar, siga o [passo a passo para montar o seu](#passo-a-passo-para-montar-o-seu).
Veja também o arquivo [CONTRIBUTING.md](CONTRIBUTING.md) com mais detalhes.

**Uma regra inegociável:** câmera e microfone **sempre** com a permissão de quem está no computador
atendido. Contribuições que tentem contornar isso não serão aceitas.

Não sabe por onde começar? Boas primeiras tarefas: traduzir as telas, melhorar o visual do painel,
adicionar busca de arquivos do PC atendido, ou uma versão para Linux/Mac.

---

## Limites e avisos

- **Plano gratuito da Cloudflare:** há um teto diário de uso. Se estourar, o acesso para até
  00:00 UTC (21h de Brasília). Confira os valores atuais no painel da Cloudflare.
- O arquivo **não tem assinatura digital**. O Windows ou o antivírus podem reclamar na primeira
  vez (é normal em programas feitos em casa).
- Sem o serviço de **controle total**, o programa não controla a tela de bloqueio nem as janelas
  de administrador.
- Envia arquivos para o outro computador, mas **não busca** arquivos de lá, e **não** transmite o
  som do computador atendido.

---

## Privacidade e segurança

- O servidor é **seu**: os dados passam pela sua conta da Cloudflare, não por terceiros.
- A **chave do painel** e as **senhas** nunca ficam no código — ficam só com você e na Cloudflare.
- Câmera e microfone dependem sempre do **sim** de quem está sendo atendido.
- Use só para acessar **os seus computadores** ou máquinas que você tem **permissão** para
  acessar. Avise sempre a pessoa que você vai assumir o controle.

---

## Créditos

Criado pelo **Professor Fagner**, com a intenção de trazer um projeto **válido para todo mundo e
sem custo** — para que qualquer pessoa possa ter o seu próprio acesso remoto e, de quebra, aprender
como um sistema desses é construído por dentro.

Se este projeto te ajudou, contribua, compartilhe e deixe uma ⭐ no repositório.

---

## Licença

[MIT](LICENSE) — pode usar, copiar, mudar e distribuir à vontade.
