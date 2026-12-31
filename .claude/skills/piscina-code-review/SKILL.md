---
name: piscina-code-review
description: Revisa mudanças no repositório Piscina Perfeita (API .NET e front React) contra as regras de multi-tenancy, autorização, estoque e segurança. Use ao revisar um PR, uma branch ou um diff deste projeto.
---

# Revisão de código — Piscina Perfeita

Use esta skill para revisar diffs deste repositório. Leia antes `Claude/CLAUDE.md` e o relatório de revisão mais recente em `Claude/`.

## Passos

1. Liste os arquivos alterados (`git diff --stat <base>...<alvo>`) e agrupe por API, front e docs.
2. Para cada arquivo, verifique os itens da checklist que se aplicam.
3. Reporte apenas problemas confirmados no código, com arquivo e linha, separados por severidade (alta, média, baixa). Não reporte estilo.

## Checklist — backend

- **Tenant:** entidade nova com dado de Local implementa `IBelongsToLocal`. Nenhum código remove ou contorna o filtro global de `Data/PiscinaPerfeitaContext.cs`.
- **Local:** `Locais` não é `IBelongsToLocal`. Endpoint que altera ou lê Local checa vínculo com o Local alvo, não só o perfil do token.
- **Autorização:** controller novo tem `[Authorize(Policy = ...)]` correta de `Authorization/Policies.cs`. Listagens com e-mail ou CPF não usam a política `Listar` sem justificativa.
- **Identidade:** o usuário que executa a ação vem de `IAuthenticatedUser`, nunca de campo do DTO.
- **Estoque:** saldo alterado só via `CalculadoraEstoque` e `ConversorUnidade`. Leitura seguida de escrita de saldo precisa de controle de concorrência.
- **Migrations:** mudança de modelo vem com migration EF Core. Nenhum SQL manual.
- **Erros:** negação de permissão retorna 403 (`PermissaoNegadaException`). Não autenticado continua 401. Nenhuma mensagem interna de exceção vai para a resposta HTTP.
- **Sessão:** troca de perfil ou de usuário em vínculo rotaciona o `security_stamp` afetado.
- **Segredos:** nenhum segredo, chave ou connection string real em código ou `appsettings*.json`.
- **Auditoria:** ações relevantes chamam `IAuditService.WriteAsync`.

## Checklist — front

- Access token só em memória. Nenhum `localStorage` para token.
- Consultas e mutações usam TanStack Query com chaves de `src/helpers/queryKeys.js`.
- Controle de UI espelha a permissão do backend, mas a regra não é só do front.
- Payloads não enviam campos que o backend ignora.
- Faixas ideais vêm do endpoint de backend, não de cópia local nova.

## Checklist — regras de negócio

- Mudança em faixa ideal, fator de conversão ou consumo de hidrômetro atualiza `Docs/` e `Roadmap.md` no mesmo diff.
- Dose ou sugestão de produto químico não é calculada por IA; vem de regra determinística.

## Formato do relatório

```
## Resumo
<uma frase sobre o risco geral>

## Problemas
- [alta|média|baixa] arquivo:linha — problema — impacto — correção sugerida

## Sem problemas em
- <áreas revisadas sem achados>
```

Se não houver problema confirmado, diga isso explicitamente.
