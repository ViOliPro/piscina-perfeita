# Revisão das correções de segurança da etapa 0

Branch revisada: `origin/fix/seguranca-etapa-0` (commit `e55d8b5`, "Corrige 4 falhas de segurança (etapa 0)"), comparada com `origin/main`.

## Resumo

- Os itens 1 (LocalService), 2 (listagem de usuários) e 4 (UsuarioId na aplicação) estão corretos e não encontrei regressão de compilação por leitura.
- O item 3 (rate limit / ForwardedHeaders) **não fecha a falha de "X-Forwarded-For aceito de qualquer origem"** registrada em `Claude/Revisao.md`. Com `Proxy:KnownProxies` vazio, que é o padrão deste commit, o ASP.NET Core passa a processar `X-Forwarded-For` de qualquer peer. Os comentários no código dizem o contrário.
- O cenário de "todos os usuários compartilham o mesmo IP do proxy" não acontece no caso vazio. Ele aparece se alguém preencher `PROXY_KNOWN_PROXIES` com um IP que não bate com o peer real do Render.
- O build da API **não rodou**: o restore do NuGet falhou com 403 do proxy (mesma limitação da sessão anterior). O build do front passou.

## Achados

### Alta

**A1. Item 3: o padrão vazio confia em `X-Forwarded-For` de qualquer origem**
- Arquivos: `PiscinaPerfeita.Api/src/Program.cs` linhas 40–44 (comentário), 61–70 (configuração), 64–65 (comentário); `.env.example` linhas 26–31; `docker-compose.yml` linhas 72–75.
- Verificado no código-fonte do ASP.NET Core (`ForwardedHeadersMiddleware.cs`): `checkKnownIps = KnownIPNetworks.Count > 0 || KnownProxies.Count > 0`. Com as duas listas limpas e vazias, esse teste dá falso e o middleware aplica `X-Forwarded-For` sem verificar o peer. O `Clear()` em `Program.cs` linhas 66–67 é justamente o que desliga a verificação.
- Consequência: os comentários de `Program.cs` linhas 40–44 ("Sem essa lista, o header é ignorado") e 64–65 estão errados. O `.env.example` linha 29 ("Vazio = o rate limit usa o IP da conexão direta") também está errado. É o mesmo problema que `Claude/Revisao.md` item 3 pede para corrigir.
- Atenuante: `ForwardLimit` tem padrão 1, então só o valor mais à direita de `X-Forwarded-For` é usado. Se o proxy do Render acrescenta o IP do cliente ao fim do header, o cliente não controla esse valor e o bypass não funciona. Isso precisa ser confirmado (ver decisão D1).
- Correção sugerida: definir `options.ForwardLimit = 1` explicitamente; manter `KnownProxies` vazio sem `Clear()` (ou usar a lista de proxies confiáveis de fato); corrigir os três comentários; e documentar que a confiança depende de o proxy anexar o header.

**A2. Item 3: o preenchimento de `PROXY_KNOWN_PROXIES` com IP errado causa bloqueio global**
- Arquivos: `Program.cs` linhas 290–327 (políticas `login` e `auth-sensitive`, particionadas por `context.Connection.RemoteIpAddress`).
- Se `Proxy:KnownProxies` for preenchido, o middleware só aceita `X-Forwarded-For` quando o peer está na lista. Se o peer for outro IP (o Render usa IPs dinâmicos, como o próprio comentário antigo registrava), o `RemoteIpAddress` vira o IP do proxy para todos os usuários. Aí o limite de 5/min de login (produção) e 10/min de `auth-sensitive` valem globalmente, e a sexta tentativa de login de qualquer pessoa em um minuto recebe 429.
- Esse é o efeito que o autor pediu para confirmar. Ele não ocorre no padrão vazio; ocorre se a lista for configurada de forma que não case com o peer real. Como o Render não tem IP fixo, configurar a lista é frágil.
- Avaliação: **não é bloqueio aceitável**. Não há como garantir a lista com IPs dinâmicos, e um erro de configuração vira indisponibilidade de login para todo o sistema.
- Correção sugerida: não depender de lista de IPs no Render. Usar `ForwardLimit = 1` com o `X-Forwarded-For` do proxy, ou limitar por identificador de conta nos endpoints autenticados. Se a lista continuar, documentar o risco no `.env.example` e no `Revisao.md`.

### Média

**M1. Front não acompanha o item 1: botões de Local para Perfil Administrador**
- `PiscinaPerfeita.Front/src/modules/locais/Locais.jsx` linhas 248, 286, 291 e 321 mostram editar/excluir para `ehSuperAdmin || ehPerfilAdmin`. O backend agora devolve 401 (`LocaisController.cs` trata `UnauthorizedAccessException` como `Unauthorized`) para esses usuários.
- O comentário da linha 170–171 diz que "o front só espelha" o backend, mas o commit não atualiza o front.
- Correção: mostrar esses botões só para `ehSuperAdmin`. Vale notar que a própria resposta 401 para falta de permissão deveria ser 403; isso já existia antes e não foi alterado.

**M2. Mesma falha do item 4 ainda aberta em outros módulos**
- `PiscinaPerfeita.Api/src/Service/Analises/AnaliseService.cs` linha 79: `UsuarioId = dto.UsuarioId ?? _user.GetUserId()`.
- `PiscinaPerfeita.Api/src/Service/Estoques/EstoqueService.cs` linhas 96 e 165: `dto.UsuarioId != Guid.Empty ? dto.UsuarioId : _user.GetUserId()`.
- `PiscinaPerfeita.Api/src/Service/MovimentacoesEstoque/MovimentacaoService.cs` linha 262: `dto.UsuarioId ?? _user.GetUserId()`.
- Essas rotas ainda aceitam `UsuarioId` do cliente, então um Operador pode atribuir análise, baixa de estoque e movimentação a outra pessoa. O item 4 só cobre aplicação de produto.
- Não verifiquei `PiscinaService`.

### Baixa

**B1. Nome da variável de ambiente no Render**
- `.env.example` linha 31 documenta `PROXY_KNOWN_PROXIES`, e o `docker-compose.yml` linha 75 mapeia para `Proxy__KnownProxies`. O `render.yaml` não tem essa chave. Quem configurar pelo painel do Render precisa usar `Proxy__KnownProxies`, não `PROXY_KNOWN_PROXIES`.

**B2. Lint não roda neste repositório**
- `yarn lint` falha: o ESLint 9 não encontra `eslint.config.*` (falha pré-existente). A verificação de variáveis sem uso foi feita por leitura. Em `Aplicacoes.jsx`, `useAuth` e `user` foram removidos e não há referências restantes.

## Verificado e OK

- **Item 1 (`LocalService.cs`)**: `GarantirSuperAdmin` é chamado apenas em `Update` (linha 123) e `Delete` (linha 161). `Create` continua usando `GarantirPodeCriarLocal`. `UsuarioLocalService` tem seu próprio método privado `GarantirSuperAdmin` (linha 239), inalterado. `Perfil` e `Role` continuam sendo usados no arquivo.
- **Item 2 (`UsuariosController.cs`)**: `GET api/clientes` passou a usar `Policies.GerenciarUsuario` (mapeado só para Administrador em `PerfilPolicyProvider.cs`). `GET /me` (`VisualizarMeuPerfil`) não foi alterado. O único consumidor do listar no front é `useUsuariosSelecionaveis`, que só chama a API quando `VIEW_USUARIO_SELETOR` está liberado; não encontrei regressão. Não verifiquei o mapeamento de `VIEW_USUARIO_SELETOR` no `AuthContext`.
- **Item 4**: `AplicacaoProdutoRequestDto` não tem mais `UsuarioId`. `_user.GetUserId()` retorna `Guid` (`IAuthenticatedUser.cs` linha 7), então o tipo de `usuarioId` está correto. Não há outra referência a `dto.UsuarioId` nesse fluxo. `mappers.js` e `Aplicacoes.jsx` não enviam mais `UsuarioId`. Um cliente antigo que ainda envie o campo terá o valor ignorado, sem erro.
- **Startup com IP inválido**: `IPAddress.TryParse` falha e lança `InvalidOperationException` antes de subir a aplicação. Isso confere com a descrição. Observação: CIDR (ex.: `10.0.0.0/8`) também é rejeitado, e a lista só aceita IPs.
- **Coerência de configuração**: `.env.example` → `docker-compose.yml` → `Proxy:KnownProxies` está consistente para execução com Docker.

## Build

- **API (`dotnet build` em `PiscinaPerfeita.Api/src`)**: **não compilou**. O restore do NuGet falhou com `NU1301`, proxy retornou 403 para `api.nuget.org`. Esta é uma limitação do ambiente, não um erro do código. O código não foi compilado; a verificação foi só por leitura.
- **Front (`yarn install --frozen-lockfile && yarn build`)**: **passou**. `vite build` concluiu sem erros (há apenas o aviso de tamanho de chunk, pré-existente).

## Decisões que precisam de confirmação humana

- **D1.** O Render acrescenta o IP do cliente ao fim de `X-Forwarded-For` (sem substituir o header)? Se sim, o A1 é mitigado pelo `ForwardLimit = 1`. Se não, o rate limit é burlável e é Alta de fato.
- **D2.** Como tratar o rate limit: (a) `ForwardLimit = 1` e comentários corrigidos, sem lista de IPs; ou (b) manter a lista, o que exige IPs fixos do Render. Recomendo (a).
- **D3.** Ocultar editar/excluir de Local para Perfil Administrador (M1) faz parte deste PR ou de outro?
- **D4.** Estender a correção do item 4 para Análise, Estoque e Movimentação (M2)?
- **D5.** Retornar 403 em vez de 401 quando a permissão é negada (hoje `UnauthorizedAccessException` → 401)?
