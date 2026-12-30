# Revisão r2 das correções de segurança da etapa 0

Branch revisada: `origin/fix/seguranca-etapa-0`, commit `8a22ea4` ("Corrige rate limit e permissões de Local; 403 em negação"), empilhado sobre `e55d8b5`. Diff considerado: `origin/main...HEAD`, 16 arquivos.

Revisão estática por leitura. O build da API não rodou (ver Build). Nada foi executado contra ambiente.

## Resumo

- **Program.cs (rate limit):** o comentário novo está correto no essencial. Com `KnownProxies`/`KnownIPNetworks` vazios, o middleware aceita `X-Forwarded-For` de qualquer peer, e `ForwardLimit = 1` usa o valor mais à direita. Isso só é seguro se o Render acrescentar o IP do cliente ao fim do header. Essa premissa não foi confirmada (ver P1). Há uma imprecisão no comentário (B1).
- **LocalService / LocaisController:** a exceção nova está bem encadeada. Os 5 actions do controller capturam `PermissaoNegadaException` antes de `UnauthorizedAccessException`. "Usuário não autenticado" continua 401.
- **Locais.jsx:** a coluna de editar/excluir só aparece com `ehSuperAdmin`. `user.role` vem do login e o default (1 = Usuário) não libera o botão. Corrige a M1 do relatório anterior.
- **UsuarioId removido:** os services não leem mais os campos removidos. Os DTOs não tinham `[Required]` nesses campos, e o JSON ignora campos extras (não há `UnmappedMemberHandling`). Porém o front continua enviando `usuarioId` em 4 telas, e o backend agora descarta o valor em silêncio (M1).
- **UsuarioId mantidos:** a justificativa de ownership se sustenta para `PiscinaRequestDto`, mas nenhum dos dois valida que o usuário pertence ao Local. Risco residual em M2.
- **Build:** `dotnet build` não restaurou pacotes (403 do proxy para api.nuget.org, NU1301). `yarn install --frozen-lockfile && yarn build` passou.

## Achados

### Alta

Nenhum achado de severidade alta confirmado nesta revisão. O item de rate limit fica como Média condicionada à premissa P1; se a premissa falhar, passa a Alta (ver A1).

### Média

**A1. Rate limit: bypass depende de o Render acrescentar o IP ao `X-Forwarded-For` (condicional, Média; vira Alta se P1 falhar)**
- `PiscinaPerfeita.Api/src/Program.cs` linhas 40–57 (configuração de `ForwardedHeadersOptions`), 374 (`UseForwardedHeaders`), 376 (`UseRateLimiter`), 271–273 (comentário do rate limit).
- Com `KnownNetworks` e `KnownProxies` vazios, o middleware não verifica o peer. Se o Render anexar o IP real ao fim do header, o último valor é o que o próprio Render observou, e o cliente não controla esse valor. Nesse caso não há bypass.
- Se o Render substituir o header ou não acrescentar nada, o cliente envia `X-Forwarded-For` com um IP novo a cada login e burla o limite de 5/min (login, produção) e 10/min (`auth-sensitive`). Nesse caso a severidade é Alta.
- O comentário assume que a API só é alcançável pelo proxy. Essa premissa também não foi confirmada, principalmente no caminho Docker, onde o Caddy fica na frente (`docker-compose.yml`).
- Ação: confirmar P1 e P2 antes de fechar o item. O `ForwardLimit = 1` explícito é a configuração certa para o padrão atual.

**M1. Front ainda envia `usuarioId` em telas cujo backend agora ignora o campo**
- Campos enviados: `Estoque.jsx:118–121` (`usuarioId`), `Analises.jsx:90–93`, `Movimentacoes.jsx:116–119`, `config/services.js:426–429` (`UsuarioId` no `contagemInventario`).
- Backend: `EstoqueRequestDto`, `AnaliseRequestDto` e `ContagemInventarioRequestDto` perderam o campo. Não há 400, porque o campo não era `[Required]` e o System.Text.Json ignora membros desconhecidos. Mas o seletor "responsável" dessas telas deixa de ter efeito. Todo registro passa a ser atribuído ao usuário logado, inclusive em edição de estoque (`EstoqueService.cs` linha 143–167, `usuarioId = _user.GetUserId()`).
- Comentários do front (`Analises.jsx:90`, `Movimentacoes.jsx:116`) afirmam que o campo é usado pelo backend, e agora isso está desatualizado.
- Não há quebra técnica, mas há mudança de comportamento que o relatório do commit não registra. Precisa de decisão (D2).

**M2. `UsuarioId` mantido em `UsuarioLocalRequestDto` e `PiscinaRequestDto` sem validação de vínculo com o Local**
- `UsuarioLocalService.Create` (`Service/UsuariosLocal/UsuarioLocalService.cs` linhas 88–94): `GarantirPodeGerenciarNoLocal` garante que o admin pertence ao Local ativo, mas `dto.UsuarioId` não é checado. Não há `GetById` do usuário alvo nem verificação de que ele é do mesmo tenant. Um Administrador consegue vincular ao próprio Local qualquer usuário cujo GUID conheça. O usuário vinculado passa a ter acesso ao Local sem ter sido convidado por esse caminho. Não há vazamento de dados de outro Local, porque a listagem de usuários já é filtrada pelo Local ativo (`UsuarioRepository.Show`, linha 40).
- `PiscinaService.Create` (`Service/Piscinas/PiscinaService.cs` linhas 90–104): valida só que o usuário existe globalmente. Como `Piscina` é `IBelongsToLocal` e `SaveChangesAsync` sobrescreve `LocalId` com o Local ativo (`Data/PiscinaPerfeitaContext.cs` linhas 281–299), o isolamento da piscina se mantém. O resíduo é a atribuição de responsabilidade (`UsuarioId`) a alguém fora do Local.
- Avaliação da justificativa: **se sustenta para a semântica** (o admin de fato escolhe quem vincular, e `UsuarioId` em piscina é um campo de responsabilidade, não de auditoria). **Não se sustenta sem validação**: o campo continua aceitando qualquer GUID. Risco residual: Média no vínculo (acesso sem convite de outro Local); Baixa na piscina.

### Baixa

**B1. Comentário de `ForwardLimit` impreciso**
- `Program.cs` linhas 42–47: "usamos só esse último valor (o do proxy imediato)". O valor mais à direita é o endereço que o último salto viu conectando, que é o cliente tal como visto pelo Render. Não é o IP do proxy. Corrigir a frase.

**B2. `Claude/Revisao.md` ainda descreve o item 3 como aberto e cita `Proxy:KnownProxies`**
- `Claude/Revisao.md` linhas 45 e 49. Atualizar quando a correção for aceita. Não impede o merge.

**B3. Comentário de `Analises.jsx` desatualizado**
- `PiscinaPerfeita.Front/src/modules/analises/Analises.jsx` linhas 90–93 (ver M1).

**B4. `Update` de Local responde 201 (pré-existente, fora do commit)**
- `Controllers/LocaisController.cs` linha 105: `return CreatedAtAction(...)` dentro de `Update`. Deveria ser `Ok`. Não alterado nesta etapa.

**B5. `UseHttpsRedirection` roda antes de `UseForwardedHeaders` (pré-existente)**
- `Program.cs` linha 331 e linha 374. Atrás de um proxy que termina TLS, o redirect enxerga `http` antes do forwarded headers e pode gerar loop. Não verifiquei o comportamento em produção. Fora do escopo deste commit.

**B6. Nome `ROLES.ADMIN` com valor 0 (`PiscinaPerfeita.Front/src/config/index.js` linhas 107–110)**
- O valor 0 corresponde a `Role.SuperAdmin`. O nome induz a erro ao ler `ehSuperAdmin = (user?.role ?? user?.Role) === ROLES.ADMIN`. Cosmético.

## Verificado e OK

- **`PermissaoNegadaException`** (`Helpers/PermissaoNegadaException.cs`): herda de `UnauthorizedAccessException`, namespace `PiscinaPerfeita.Api.Helpers`, construtor `(string)` com `base(message)`. Compila por leitura.
- **Lançamentos em `LocalService.cs`:** `GarantirSuperAdmin` (linha 178), `GarantirPodeCriarLocal` (linha 199) e `GarantirAcessoAoLocal` (linha 259) lançam `PermissaoNegadaException`. As três mensagens de "Usuário não autenticado no sistema." (linhas 45, 193, 252) continuam `UnauthorizedAccessException`, então seguem 401.
- **Ordem de catch em `LocaisController.cs`:** `Get` (35 antes de 39), `GetById` (63 antes de 67), `Create` (83 antes de 87), `Update` (111 antes de 115), `Delete` (135 antes de 139). `KeyNotFoundException` vem antes e não conflita.
- **Consumidores de `ILocalService`:** só `LocaisController`. Por isso a mudança de 401 para 403 não afeta outros controllers.
- **Usings:** `LocaisController.cs` e `LocalService.cs` importam `PiscinaPerfeita.Api.Helpers`. `ImplicitUsings` está habilitado, então `List<>` no `Program.cs` compila.
- **`UseForwardedHeaders` (374) antes de `UseRateLimiter` (376)**, e o limitador usa `context.Connection.RemoteIpAddress` (linhas 290–327 de `Program.cs`, conforme o relatório anterior).
- **Nenhuma referência restante a `Proxy:KnownProxies`, `PROXY_KNOWN_PROXIES` ou `Proxy__KnownProxies`** em código, `.env.example`, `docker-compose.yml` ou `render.yaml`. Só `Claude/Revisao.md` (B2) e o comentário de `Program.cs` linha 44 citam o nome.
- **UsuarioId removido de `AnaliseRequestDto`, `EstoqueRequestDto` e `ContagemInventarioRequestDto`:** nenhum `dto.UsuarioId` restante em `AnaliseService`, `EstoqueService` ou `MovimentacaoService`. Em `EstoqueService.Update`, `usuarioId` é declarado (143) antes do uso (167 e 176). Os campos removidos não tinham `[Required]`.
- **`Locais.jsx`:** o botão de coluna (linha 250) usa só `ehSuperAdmin`. O botão "+ Novo local" e o modal (linhas 288–323) continuam com `ehSuperAdmin || ehPerfilAdmin`, o que está correto: o backend permite criar para Perfil Administrador. O modal serve para criar e editar, mas a edição só é alcançável pela coluna, que está restrita. Resolve M1 do relatório anterior.
- **Default de `role`:** `config/mappers.js` linha 59 usa `?? 1` (Usuário). `ehSuperAdmin` fica falso quando o campo está ausente.
- **Mapeamento de `Role`:** `SuperAdmin = 0`, `Usuario = 1` (`Models/RecordDto.cs` linhas 30–34), coerente com `ROLES` no front.

## Premissas não confirmadas

- **P1.** O Render acrescenta o IP do cliente ao fim de `X-Forwarded-For` e não substitui o header. Não há documentação consultada nesta revisão. Confirmar no painel ou com um request de teste ao serviço de staging, enviando um `X-Forwarded-For` forjado e observando o `RemoteIpAddress` (ou o `Retry-After` do limitador).
- **P2.** A API só é alcançável pelo proxy do Render (sem conexão direta à aplicação). No Docker, confirmar que o Caddy acrescenta ao header em vez de substituí-lo.
- **P3.** O frontend não depende de o backend aceitar `usuarioId` para atribuição (ver M1). Confirmar com o dono do produto se o seletor deve continuar existindo.

## Build

- **API (`dotnet build` em `PiscinaPerfeita.Api/src`):** **não compilou.** O restore falhou com `NU1301`, proxy retornou 403 para `api.nuget.org` (20 conexões recusadas). Mesma limitação da sessão anterior. O código não foi compilado; a verificação foi só por leitura.
- **Front (`yarn install --frozen-lockfile && yarn build`):** **passou.** `vite build` concluiu, 152 módulos. Avisos: peer dependency de `@vitejs/plugin-basic-ssl` e chunks acima de 500 kB (pré-existente).
- **Testes:** o commit `ce61e2a` (`test/seguranca-etapa-0`) tem testes para `LocalService`, `PerfilPolicy` e `AplicacaoProduto`. Não estão na branch revisada e não puderam ser executados pelo mesmo motivo do restore.

## Decisões que precisam de confirmação humana

- **D1.** Confirmar P1 e P2 antes de aceitar o item de rate limit. Se o Render substituir o header, o item vira Alta e a solução é outra (limitar por conta nos endpoints autenticados, ou usar o proxy de fato confiável).
- **D2.** Manter o seletor de responsável nas telas de estoque, análise e movimentação (M1)? Se sim, restaurar a leitura do campo com validação de permissão. Se não, remover o seletor do front e os comentários desatualizados.
- **D3.** `UsuarioLocal.Create` deve exigir que o usuário alvo já pertença ao tenant ou exista convite? Hoje qualquer GUID é aceito (M2).
- **D4.** `Piscina.UsuarioId` deve ser validado contra o Local ativo? Hoje não (M2, Baixa).
- **D5.** Aceitar a troca de 401 para 403 nas negações do `LocaisController`, como no commit. O front trata 401 como sessão expirada? Não verifiquei; se sim, 403 é o comportamento correto.
