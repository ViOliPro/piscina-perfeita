---
name: piscina-testes
description: Escreve e executa testes do repositório Piscina Perfeita (backend .NET com xUnit e front com Vite). Use ao criar testes para estoque, conversão de unidades, autorização, vínculo de usuário, hidrômetro ou componentes do front.
---

# Testes — Piscina Perfeita

Antes de escrever testes, confira se o projeto já existe com `find . -name '*.Tests.csproj'` e leia `Claude/CLAUDE.md`.

## Backend (.NET)

- Projeto em `PiscinaPerfeita.Api/tests/PiscinaPerfeita.Api.Tests/`, com xUnit e Moq.
- Execução: `dotnet test` nesse projeto. Antes, `dotnet restore` precisa acessar `api.nuget.org`.
- Priorize testes sem banco para: `CalculadoraEstoque`, `ConversorUnidade`, `PerfilPolicyProvider`, `PerfilHandler`, `LocalService`, `UsuarioLocalService` e os controllers que mapeiam `PermissaoNegadaException` para 403.
- Para autorização, construa `ClaimsPrincipal` com as claims `perfil`, `local_id` e `ClaimTypes.Role` usadas em `TokenService`.
- Teste que depende de SQL do PostgreSQL é de integração e não roda por padrão.
- Nomes em português, no padrão `Metodo_Cenario_ResultadoEsperado`.
- Não coloque credenciais reais nos testes.

## Front (React + Vite)

- Não há framework de teste no front. Valide com `yarn lint` (hoje não roda, falta configuração do ESLint) e `yarn build` em `PiscinaPerfeita.Front`.

## Antes de dar um teste como aprovado

1. Ele falha no código antigo quando a regra é o bug, se for possível verificar.
2. Ele passa no código novo.
3. Não depende de ordem, data atual ou rede.
4. Não contém segredo ou connection string real.

## Relatório

Informe o comando executado, o total de testes, os que falharam e, se algo não rodou por falta de SDK ou de acesso ao NuGet, diga qual e por quê.
