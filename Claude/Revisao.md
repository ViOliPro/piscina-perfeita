# Revisão do repositório — Piscina Perfeita

Revisão feita sobre o commit `affabb3` (branch `main`). Foco em segurança, isolamento entre Locais e regras de negócio do estoque e das análises. Os itens abaixo foram conferidos no código; onde a dúvida é sobre a intenção do negócio, está marcado como **a confirmar**.

Não há testes automatizados no repositório. Nada aqui foi executado; a revisão é estática.

## Resumo

| # | Severidade | Área | Problema |
|---|---|---|---|
| 1 | Alta | Autorização / multi-tenant | Admin de um Local consegue alterar e excluir qualquer Local |
| 2 | Alta | Autorização / PII | Visualizador lista usuários com e-mail e CPF |
| 3 | Alta | Rate limit | `X-Forwarded-For` era aceito de qualquer origem; limite de login podia ser burlado (**corrigido no código; falta confirmar em produção**) |
| 4 | Alta | Estoque | Lançamentos concorrentes podem gerar saldo errado ou negativo |
| 5 | Média | Estoque / unidades | Conversão de `cx` e `sc` para `un` é 1:1 e uso por produto soma unidades diferentes sem aviso |
| 6 | Média | Auditoria | Aplicação aceita `UsuarioId` de outro usuário |
| 7 | Média | Análises | Faixas ideais no código diferem dos alertas descritos na especificação (**a confirmar**) |
| 8 | Média | Sessão | Refresh token sem detecção de reuso |
| 9 | Baixa | Autenticação | Diferença de tempo revela se o e-mail existe |
| 10 | Baixa | Erros | Alguns controllers devolvem `ex.Message` em 400 |
| 11 | Baixa | Seed | Falha no startup se `ADMIN_PASSWORD` não estiver definido |
| 12 | Baixa | Testes | Nenhum teste automatizado |

## Detalhes

### 1. Admin de um Local pode alterar e excluir outros Locais (Alta)

- `Service/Locais/LocalService.cs`, `Update` e `Delete`: chamam `GarantirSuperAdmin()`.
- `GarantirSuperAdmin()` aceita quem tem `Role == SuperAdmin` **ou** `Perfil == Administrador` no perfil **ativo do token**. Não verifica se o usuário tem vínculo com o Local `id` informado.
- Resultado: um Administrador do condomínio A, com o token do A, pode chamar `DELETE /api/locais/{id-do-B}` e `PUT /api/locais/{id-do-B}`.
- A mensagem de erro diz "Somente um SuperAdmin pode gerenciar Locais", o que contradiz o comentário de `Create` e o `Authorize.md`.

**Correção sugerida:** em `Update` e `Delete`, exigir `Role == SuperAdmin`. Se a intenção for que o Administrador gerencie o próprio Local, usar `GarantirAcessoAoLocal(id)` e checar o perfil desse vínculo. **A confirmar** qual é a regra desejada.

### 2. Visualizador lista usuários com CPF (Alta)

- `Controllers/UsuariosController.cs`, linha 33: `GET /api/usuarios` usa `Policies.Listar`, que inclui `Visualizador`.
- O retorno (`UsuarioResponseDto`) inclui `Email` e `Cpf` (`Service/Usuarios/UsuarioService.cs`, `Show`).
- `Authorize.md` define que listar usuários é só para Administrador.

**Correção sugerida:** trocar para `Policies.GerenciarUsuario`. Avaliar também remover o CPF da resposta de listagem.

### 3. Rate limit por IP pode ser burlado (Alta)

- No commit revisado, `Program.cs` limpava `KnownIPNetworks` e `KnownProxies` em `ForwardedHeadersOptions`. Com isso, o middleware aceitava `X-Forwarded-For` vindo de qualquer cliente. A configuração atual está em `Extension/RateLimitConfig.cs` (ver situação abaixo).
- `UseForwardedHeaders()` roda antes de `UseRateLimiter()`, e o limite usa `context.Connection.RemoteIpAddress`. Esse valor vinha de `X-Forwarded-For`.
- Consequência apontada na revisão: as políticas `login` (5 por minuto em produção) e `auth-sensitive` (10 por minuto) poderiam ser burladas trocando o IP a cada requisição.
- Evidência de produção (consulta aos `AuditLogs` em 31/12/2026): os eventos `Auth.LoginSuccess` e `Auth.LoginFailure` só tinham IPs internos do Render (`10.x`). O último valor de `X-Forwarded-For` não é o IP do cliente, então o limite não separava os clientes corretamente e a auditoria gravava o IP errado.

**Situação: corrigido no código.** O tráfego público do Render passa pelo Cloudflare, e a API passou a ler o IP do cliente de `CF-Connecting-IP`, como o [Render recomenda](https://render.com/articles/host-pocketbase-on-render). O Cloudflare escreve esse header e rejeita com 403 a requisição pública que já traga um. No `docker-compose`, sem Cloudflare, o `Caddyfile` sobrescreve o header com o IP da conexão. Sem o header, vale o IP da conexão.

- **Risco restante:** a rede privada do Render não passa pelo Cloudflare; outro serviço nessa rede poderia enviar qualquer valor.
- **Falta confirmar após o deploy:** os novos `AuditLogs` de login devem trazer o IP público do cliente, não `10.x`. Os registros antigos continuam com o IP interno.

### 4. Estoque sem controle de concorrência (Alta)

- `Service/AplicacoesProduto/AplicacaoProdutoService.cs`, `Create`: lê `QuantidadeAtual`, calcula o novo saldo com `CalculadoraEstoque` e grava o valor calculado.
- `Repository/AplicacoesProduto/AplicacaoProdutoRepository.cs`, `Create`: sobrescreve `estoque.QuantidadeAtual` sem checar versão.
- Não há `IsConcurrencyToken` nem `xmin` no modelo (busca em todo o código).
- Dois lançamentos simultâneos do mesmo produto no mesmo depósito leem o mesmo saldo. A regra "saldo não pode ficar negativo" pode ser violada, e uma baixa pode se perder.
- O mesmo padrão existe em `MovimentacaoService` (`MovimentacoesEstoque`) e nos ajustes de inventário.

**Correção sugerida:** adicionar `xmin` como token de concorrência do PostgreSQL (`UseXminAsConcurrencyToken`) ou uma coluna `RowVersion`, ou fazer o débito com `UPDATE ... SET quantidade = quantidade - @q WHERE id = @id AND quantidade >= @q`. Tratar a exceção de concorrência com nova tentativa ou erro claro.

### 5. Conversão de unidades (Média)

- `Helpers/Conversoes/ConversorUnidade.cs`: `cx`, `sc` e `un` têm fator 1 na família "unidade". Assim, 1 `cx` vira 1 `un`. Na prática uma caixa tem várias unidades. **Isso é um erro de regra**, a menos que o produto nunca seja lançado em caixa. Sugestão: exigir fator de conversão cadastrado no produto para unidades de contagem.
- `Service/AplicacoesProduto/AplicacaoProdutoService.cs`, `ObterUsoProdutos`: quando a conversão falha, o código soma a quantidade bruta ao total (`catch` com `total += l.Quantidade`). Assim, 500 mL + 2 L aparecem como 502 L. O bloco comenta que isso evita "descartar o registro do gráfico", mas o total fica errado e sem aviso.

**Correção sugerida:** retornar a linha com indicador de unidade incompatível em vez de somar; no `ConversorUnidade`, tratar `cx`/`sc` como unidades que exigem fator explícito.

### 6. Usuário pode ser informado na aplicação (Média)

- `Dtos/Request/AplicacaoProdutoRequestDto.cs` aceita `UsuarioId`. Em `Create`, `dto.UsuarioId ?? _user.GetUserId()` usa o valor enviado pelo cliente.
- Um Operador pode registrar uma aplicação em nome de outro usuário, e a auditoria e `UsuarioId` ficam com esse valor.

**Correção sugerida:** remover `UsuarioId` do DTO e usar sempre o usuário autenticado.

### 7. Faixas ideais e alertas (Média, a confirmar)

| Parâmetro | `Docs/Documentacao de contexto.md` (RF003, alerta) | `Helpers/AnaliseFaixasIdeais.cs` (faixa ideal) |
|---|---|---|
| pH | < 7,0 ou > 7,8 | 7,2 a 7,8 |
| Cloro livre | < 1,0 ou > 5,0 ppm | 1,0 a 3,0 |

- Não está claro se a faixa ideal e o alerta são conceitos diferentes (faixa ideal para o gráfico, alerta para a ação) ou se um dos valores está desatualizado.
- Há também a duplicação em `PiscinaPerfeita.Front/src/config/index.js` (`ANALISE_FAIXAS`), que o próprio comentário de `AnaliseFaixasIdeais.cs` reconhece.

**Ação:** confirmar a regra com o negócio, atualizar a especificação ou o código, e remover a cópia do front.

### 8. Refresh token sem detecção de reuso (Média)

- `Service/Account/TokenService.cs`, `ValidarERotacionarRefreshTokenAsync`: o token usado é revogado e um novo é emitido. Se um token já revogado for apresentado de novo, a requisição é recusada, mas as sessões derivadas do mesmo login não são encerradas.
- O cookie tem `SameSite=None`. O endpoint `POST /api/account/refresh` não tem proteção CSRF. O impacto é baixo (força logout e rotação), mas vale revisar.

**Correção sugerida:** registrar uma família por login e revogar a família inteira ao detectar reuso.

### 9. Enumeração de e-mail por tempo (Baixa)

- `Service/Account/AccountService.cs`, `ValidacaoDadosLogin`: se o e-mail não existe, a resposta volta antes do `BCrypt.Verify`. A diferença de tempo revela se o e-mail está cadastrado. A mensagem de erro é a mesma.
- **Correção sugerida:** executar um hash BCrypt fictício quando o usuário não existir.

### 10. Mensagens internas em 400 (Baixa)

- `Controllers/MovimentacoesController.cs`, `Get`: `catch (Exception ex)` devolve `ex.Message` com status 400. Mensagens de exceções não previstas podem vazar detalhes internos. O mesmo padrão aparece em outros controllers.

### 11. Seed sem senha (Baixa)

- `Data/DbInitializer.cs`: `BCrypt.HashPassword(configuration["ADMIN_PASSWORD"])` lança exceção se a variável não existir, e o startup falha. Isso é aceitável como fail-fast, mas a mensagem é ruim. Validar antes com uma mensagem clara.

### 12. Sem testes automatizados (Baixa)

- Não há projeto de testes no backend nem testes no front. As regras de estoque, conversão e autorização são boas candidatas a testes unitários. Prioridade: `CalculadoraEstoque`, `ConversorUnidade`, `GarantirSuperAdmin` e as políticas de `PerfilPolicyProvider`.

## Pontos positivos

- Filtro global por Local em todas as entidades que implementam `IBelongsToLocal`.
- Validação de `security_stamp` a cada requisição autenticada. O stamp é rotacionado em alterações de vínculo do usuário (`UsuarioLocalService`), o que invalida tokens já emitidos. **Confirmar** se a troca de senha também rotaciona o stamp.
- BCrypt para senhas e hash SHA-256 para refresh tokens.
- CORS restrito fora de Development, com falha no startup se faltar configuração.
- Handler global de exceção, sem vazar stack trace.
- Front guarda o access token só em memória.
- Dockerfile da API roda com usuário não-root e tem HEALTHCHECK.

## Observações sobre o processo

- Push em `main` dispara deploy automático no Render (ver `.github/workflows/`). Mudanças em `Claude/` e `Docs/` não disparam deploy.
- `.gitignore` lista `/src/appsettings.json`, mas o caminho real é `PiscinaPerfeita.Api/src/appsettings.json`. Os arquivos estão versionados. Hoje contêm só placeholders, mas o `.gitignore` não faz o que parece.
