---
name: piscina-fluxo-git
description: Padrão de branches, commits e pull requests do repositório Piscina Perfeita, com a regra de não fazer push em main e de deploy automático. Use ao criar branch, commitar ou preparar entrega de qualquer mudança neste projeto.
---

# Fluxo git — Piscina Perfeita

## Regras

- Não faça push direto em `main` para código de `PiscinaPerfeita.Api/` ou `PiscinaPerfeita.Front/`. Push em `main` dispara deploy pelo Auto-Deploy do Render; os workflows em `.github/workflows/` só validam o build.
- Mudanças só em `Claude/` ou `.claude/` também só vão para `main` quando o usuário pedir, e podem disparar deploy da API.
- Não faça merge sem pedido explícito.
- Abra um único PR para `main` ao final de cada etapa, depois de implementação, revisão e testes. Confira antes com `gh pr list` se a branch já tem PR. Subagentes não abrem PR.
- Não commite `.env`, `appsettings.Development.json` com credenciais ou chaves JWT.

## Branches

- Correção de segurança: `fix/<assunto-curto>`.
- Funcionalidade: `feat/<assunto-curto>`.
- Testes de uma mudança: `test/<assunto-curto>`, criada a partir da branch da mudança.
- Revisão: `review/<assunto-curto>`, criada a partir da branch revisada, com o relatório como arquivo novo.
- Crie a branch a partir de `main` atualizada, salvo quando indicado o contrário.

## Commits

- Identidade do agente: `git -c user.name="Claude" -c user.email="noreply@anthropic.com" commit -m "..."`.
- Mensagem curta, no imperativo, em português, explicando o porquê quando não for óbvio.
- Um commit por assunto. Não misture correção com refatoração.

## Antes de dar a branch como pronta

1. `git status` limpo, sem arquivo fora do escopo.
2. Build da API e do front passando (ver `Claude/CLAUDE.md`).
3. Testes da branch passando, se existirem.
4. `git push -u origin <branch>` somente da própria branch.

## Entrega

Informe o nome da branch, o hash do último commit, o resultado da validação e o link do PR aberto. O merge é do usuário.
