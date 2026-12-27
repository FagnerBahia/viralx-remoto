# Viral X Remoto

Acesso remoto com ID e senha, com a identidade do oplanoviralx.com.

| Parte | O que é |
|---|---|
| `cloudflare/` | Servidor (Worker), o seu painel, a página de download e o app pronto para baixar. |
| `app/` | O programa que a pessoa abre no computador que será atendido. |
| `GERAR-APP.ps1` | Cria o `ViralXRemoto.exe` apontando para o seu endereço. |

## Publicar na Cloudflare

Dentro da pasta `cloudflare`:

1. Entrar na conta (abre o navegador; clique em **Allow**):

   ```powershell
   npx wrangler@4 login
   ```

2. Publicar. A Cloudflare mostra o endereço, algo como `https://viralx-remoto.SEUNOME.workers.dev`:

   ```powershell
   npx wrangler@4 deploy
   ```

3. Criar a chave do painel (longa, só sua, 12 caracteres ou mais):

   ```powershell
   npx wrangler@4 secret put CHAVE_PAINEL
   ```

4. Voltar à pasta `viralx-remoto`, gerar o app com o endereço do passo 2 e publicar de novo:

   ```powershell
   powershell -ExecutionPolicy Bypass -File .\GERAR-APP.ps1 -Servidor https://viralx-remoto.SEUNOME.workers.dev
   ```

## No seu site (Hostinger)

Adicione um botão apontando para `https://viralx-remoto.SEUNOME.workers.dev/suporte`.

## No dia a dia

1. Envie para a pessoa o link do seu site ou o link `/suporte`.
2. Ela baixa, abre o arquivo e passa o **ID** e a **senha**.
3. Você abre o seu endereço (o painel), digita os dois e a sua chave.
4. Ela clica em **Permitir**.

Para o **seu próprio PC**: abra o app nele, clique em **Permitir acesso sem ninguém presente**,
crie uma senha e marque **Abrir junto com o Windows**.

## Câmera e voz

No painel, câmera e microfone são opcionais e vêm desmarcados. No computador atendido, a pessoa marca se aceita
ver e se aceita ouvir. A câmera e o microfone dela não são usados.

Para ouvir o **som do próprio computador atendido** (música, vídeo, alarmes), clique em **Som do PC**
no painel; a pessoa atendida precisa marcar **"Deixar ouvir o som deste PC"** para permitir.

## Limites e avisos

- Plano gratuito da Cloudflare: há um teto diário de uso (100.000 requisições e 13.000 GB-s do Durable Object).
  Se estourar, o acesso para até 00:00 UTC (21h de Brasília). Confira os valores atuais no painel da Cloudflare.
- O arquivo não tem assinatura digital. O Windows ou o antivírus podem reclamar.
- Não controla a tela de bloqueio, o pedido de permissão de administrador nem janelas abertas como administrador.
- Envia arquivos para o outro computador (até 200 MB), mas não busca arquivos de lá.
