# Como contribuir com o Viral X Remoto

Obrigado por querer ajudar! Este projeto foi criado pelo **Professor Fagner** para ser **útil para
todo mundo e sem custo**. Qualquer contribuição conta: código, tradução, documentação, testes,
relato de problemas ou ideias.

## O jeito rápido

1. **Fork** — clique em *Fork* no repositório para ter uma cópia na sua conta.
2. **Branch** — crie um branch para a sua mudança:
   ```bash
   git checkout -b minha-melhoria
   ```
3. **Faça a mudança** e teste (veja abaixo).
4. **Commit e push** para o seu fork.
5. **Pull Request** — abra um PR explicando **o que** você mudou e **por quê**.

Não precisa ser programador para ajudar: correções de texto, tradução das telas e sugestões de
melhoria também são contribuições valiosas. Para relatar um problema ou sugerir algo, abra uma
*Issue*.

## Como rodar e testar

O passo a passo completo está no [README](README.md#passo-a-passo-para-montar-o-seu). Em resumo:

- **Servidor (Cloudflare):** dentro de `cloudflare/`, use `npx wrangler@4 login` e
  `npx wrangler@4 deploy`. Dá para testar localmente com `npx wrangler@4 dev`.
- **App (Windows):** gere o `.exe` com `GERAR-APP.ps1` apontando para o seu endereço. Ele compila
  com o `csc.exe` que já vem no Windows — não precisa instalar nada.
- Teste sempre entre **dois computadores** (ou duas sessões) antes de abrir o PR.

## Onde cada coisa fica

| Pasta/arquivo | O que é |
|---|---|
| `cloudflare/worker.js` | O servidor que liga os dois lados. |
| `cloudflare/public/` | O painel (`index.html`), a página de download (`suporte.html`) e a de câmera (`camera.html`). |
| `app/*.cs` | O programa em C# do computador atendido. |
| `GERAR-APP.ps1` | Monta o `.exe` com o seu endereço embutido. |

## Boas primeiras tarefas

- Traduzir as telas e mensagens para outros idiomas.
- Melhorar o visual do painel.
- Buscar arquivos **do** computador atendido (hoje só envia **para** ele).
- Transmitir o **som** do computador atendido.
- Uma versão para **Linux** ou **Mac**.
- Melhorar a documentação.

## Regras do projeto

- **Câmera e microfone sempre com permissão** de quem está no computador atendido. Contribuições
  que tentem ligar a câmera/microfone da pessoa sem o consentimento dela **não serão aceitas**.
- **Não enfraqueça proteções de segurança** do Windows por padrão (por exemplo, mudar o UAC
  sozinho). Essas escolhas são sempre do dono da máquina.
- **Nada de segredos no código:** não envie chaves, senhas, tokens ou dados de conta. O
  `.gitignore` já protege os arquivos sensíveis — confira antes de commitar.

## Licença

Ao contribuir, você concorda que a sua contribuição será distribuída sob a licença
[MIT](LICENSE) do projeto.
