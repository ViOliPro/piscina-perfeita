# CLAUDE.md — Piscina Perfeita

Guia para o Claude Code trabalhar neste repositório. Leia também `Claude/Revisao.md` para os problemas conhecidos.

## Visão geral

SaaS multi-tenant para gestão de piscinas (estoque químico, análises de água, aplicações de produto, hidrômetro). Tenant = **Local** (condomínio/cliente). Todo dado de negócio pertence a um Local.

- `PiscinaPerfeita.Api/` — ASP.NET Core (.NET 10), EF Core + PostgreSQL (Neon), JWT + BCrypt.
- `PiscinaPerfeita.Front/` — React 18 + Vite (SPA), TanStack Query, módulos por feature em `src/modules/`.
- `Docs/` — documentação técnica, DER, termos e política de privacidade (texto em português).
- `Roadmap.md` — versões entregues e plano. Atualize-o ao concluir uma versão.

## Comandos

```bash
# Ambiente completo (API + front + Postgres + Caddy)
cp .env.example .env && docker compose up --build

# API (sem Docker). Requer appsettings.Development.json preenchido ou variáveis de ambiente.
cd PiscinaPerfeita.Api/src && dotnet run

# Front
cd PiscinaPerfeita.Front && yarn install && yarn dev   # dev server
cd PiscinaPerfeita.Front && yarn build                  # build de produção
cd PiscinaPerfeita.Front && yarn lint

# Testes da API (xUnit)
cd PiscinaPerfeita.Api/tests/PiscinaPerfeita.Api.Tests && dotnet test
```

Os testes automatizados cobrem só a API; o front não tem testes. Validar mudanças com `dotnet build`, `dotnet test` e `yarn build` no mínimo.

## Regras de backend

- **Tenant:** entidades que implementam `IBelongsToLocal` recebem filtro global em `Data/PiscinaPerfeitaContext.cs`. Não remova nem contorne esse filtro. Entidades novas com dado de Local devem implementar a interface.
- **Local não é `IBelongsToLocal`** (`Models/Local.cs`). Qualquer endpoint que mexe em Locais precisa checar o vínculo do usuário com o Local alvo explicitamente.
- **Autorização:** controllers usam `Policies.*` (`Authorization/Policies.cs` e `PerfilPolicyProvider.cs`). Os perfis são `Administrador`, `Operador` e `Visualizador`; o papel global é `SuperAdmin` ou `Usuario`. O `SuperAdmin` passa em qualquer política de perfil.
- **Perfil ativo:** vem da claim `perfil` do JWT, que reflete o Local ativo (`local_id`). Trocar de Local emite novo token (`POST /api/account/SwitchLocal`).
- **Sessão:** access token de 1h, validado com `security_stamp` a cada requisição. O refresh token vai em cookie `pp_refresh` (HttpOnly, path `/api/account`) e é guardado só como hash SHA-256.
- **Estoque:** mudanças de saldo passam por `Helpers/Estoque/CalculadoraEstoque.cs` e `Helpers/Conversoes/ConversorUnidade.cs`. Não duplique essa lógica nos services.
- **Faixas ideais de análise:** fonte única em `Helpers/AnaliseFaixasIdeais.cs`, exposta por `GET /api/analises/qualidade-agua`.
- **Transações:** use `IUnitOfWork.ExecuteAsync`. O banco tem `EnableRetryOnFailure`, então não abra transação manual fora dele.
- **Auditoria:** ações relevantes passam por `IAuditService.WriteAsync` (tabela `AuditLogs`).
- **Exclusão de usuário:** nunca apague `Usuario` fisicamente; o histórico aponta para ele. O Administrador remove o vínculo com o próprio Local; o SuperAdmin desativa a conta (`ExcluidoEm`) e anonimiza os dados pessoais. **Não crie filtro global em `Usuario`**: a navegação é obrigatória, e piscinas e histórico sumiriam. O filtro fica nas buscas de `UsuarioRepository`; query nova que busque usuário direto no contexto precisa checar `ExcluidoEm == null`.
- **Migrations:** só via EF Core (`dotnet ef migrations add ...`). Nunca altere o banco manualmente. A API aplica migrations no startup.
- **Erros:** controllers devolvem mensagens em português em `{ message = ... }`. Exceções não previstas caem no handler global (500 genérico).

## Regras de frontend

- O access token fica **só em memória** (`src/config/services.js`). Não grave token em `localStorage`.
- Dados do usuário (sem token) ficam em `localStorage` via `context/AuthContext.jsx`.
- Permissões de UI vêm de `src/helpers/Permissions.js` e `src/layout/nav.config.js`. Espelhe as regras do backend, mas nunca confie só no front.
- Consultas e mutações usam TanStack Query com chaves em `src/helpers/queryKeys.js`.
- As faixas de análise ainda estão duplicadas no front (`src/config/index.js` com `ANALISE_FAIXAS`). Prefira o endpoint de backend ao criar telas novas.

## Convenções

- Código de domínio, nomes de entidades e mensagens ao usuário em **português**, como no restante do código. Mantenha o estilo existente.
- Comentários explicam o *porquê* da regra. Evite comentário que só repete o código.
- Commits e PRs: mensagens curtas em português ou inglês, no estilo do histórico (`git log`).
- Deploy: push em `main` dispara GitHub Actions que chamam o deploy hook do Render (API se `PiscinaPerfeita.Api/**` mudou; front se `PiscinaPerfeita.Front/**` mudou). Mudanças só em `Docs/` ou `Claude/` não disparam deploy.

## Cuidados

- Não commite `.env`, `appsettings.Development.json` com credenciais reais ou chaves JWT.
- Não remova a checagem de `security_stamp` nem o `[Authorize]` padrão (`FallbackPolicy` em `Program.cs`).
- Ao alterar regra de negócio, atualize também `Docs/Documentacao Tecnica.md` e a seção de regras do `Roadmap.md`.
