# Revisão final das correções de segurança da etapa 0

Diff revisado: `origin/main...fix/seguranca-etapa-0-final`, commit `1ab4361` (6 commits, 19 arquivos). Revisão por leitura do código, com build da API e do front. Nenhum teste automatizado foi executado.

## Resumo

O diff não introduz problema de severidade alta ou média. Há dois achados baixos de documentação. Fora do diff, a revisão encontrou um problema **alto pré-existente**: excluir um usuário apaga as piscinas pelas quais ele responde, inclusive em outros Locais (A1).

## Achados introduzidos por este diff

### Alta e média

Nenhum.

### Baixa

**B1. `CLAUDE.md` aponta para um projeto de testes que não existe nesta branch**
- `Claude/CLAUDE.md`, seções "Comandos" e "Validar mudanças": citam `PiscinaPerfeita.Api/tests/PiscinaPerfeita.Api.Tests`. O diretório só existe nas branches `test/*`.
- Impacto: se esta branch for mesclada sozinha, a instrução fica errada. Não há problema se o PR sair da branch de testes, como planejado.
- Sugestão: mesclar correções e testes juntos.

**B2. Documentação de serviços ficou desatualizada**
- `Docs/DocumentacaoServicosCore.md:170`: "valida se o usuário responsável existe". Isso descrevia o usuário recebido na requisição. Agora a criação usa o usuário logado e a edição preserva o original.
- Sugestão: ajustar a frase. `Docs/Documentacao Tecnica.md:44` e `Roadmap.md:128` estão corretos.

## Achados pré-existentes

### Alta

**A1. Excluir um usuário apaga em cascata dados de qualquer Local**
- A FK `Piscinas.UsuarioId` é `ON DELETE CASCADE` (`Migrations/20260620235842_InitialCreate.cs:108-113`, confirmada no snapshot). `Analises`, `Estoques`, `MovimentacoesEstoque` e `AplicacoesProduto` também têm cascade a partir do usuário, segundo o snapshot.
- `UsuarioRepository.Delete` (linhas 141-151) remove o usuário de fato. `DELETE /api/usuarios/{id}` aceita Administrador (`UsuariosController.cs`, política `GerenciarUsuario`).
- `UsuarioService.GarantirUsuarioNoTenantAtual` (linhas 208-234) só exige vínculo ativo do alvo com o Local do Administrador e só protege o Administrador Pai **desse** Local.
- Impacto: um Administrador do Local A que exclui um usuário também vinculado ao Local B apaga as piscinas desse usuário em B, com as análises delas. O filtro global não protege, porque a cascata ocorre no banco. A tela só avisa "Esta ação não pode ser desfeita" (`Usuarios.jsx:604`).
- Limite: a exclusão pode falhar em parte dos casos, por exemplo quando uma análise é referenciada por uma aplicação (`Restrict`) ou quando há movimentações de outros usuários na piscina.
- Relação com este diff: a cascata não foi criada aqui, mas a D1 retirou a única forma de transferir a piscina para outro responsável antes de excluir o usuário.
- Sugestão, dependente de decisão: Administrador remove só o vínculo; exclusão real fica com o SuperAdmin e é recusada se houver dados associados. Como alternativa, `Restrict` nas FKs ou desativação do usuário.
- Confirmado por leitura; não reproduzido em banco.

### Baixa

- **B3.** `UsuarioService.cs:218` e `:231`: negação de permissão lança `UnauthorizedAccessException`, que `UsuariosController` devolve como 401. Contraria a regra de 403 e faz o front tentar renovar a sessão (`services.js:123-124`). Os demais serviços não foram varridos em busca do mesmo caso.
- **B4.** `PiscinaService.Create` por SuperAdmin sem Local ativo: `SaveChangesAsync` lança `InvalidOperationException` (`PiscinaPerfeitaContext.cs:289-293`), que `PiscinasController.Create` não trata. O usuário recebe 500 genérico em vez da orientação para selecionar um Local.
- **B5.** `PiscinaRequestDto.cs:8` ainda expõe `LocalId`, que é ignorado: na criação o contexto o sobrescreve e na edição ele não é lido. Não há vazamento entre Locais.
- **B6.** `PiscinasController .cs:112` e `LocaisController.cs:105`: `Update` responde 201 em vez de 200.
- **B7.** Permissões divergentes: a API deixa o Operador cadastrar e editar piscinas (`PerfilPolicyProvider.cs:20-21`), mas o front não lhe dá nenhuma permissão de `PISCINAS`, nem de visualização (`Permissions.js`, bloco do Operador).
- **B8.** Textos desatualizados: `Claude/Roadmap-Ordem.md` itens 1 a 4 e 10a descrevem como atuais problemas já corrigidos. `Docs/Documentacao Tecnica.md`, seções 3.4, 5 e 6, diz que a exclusão de usuário é só do SuperAdmin, o que o código não faz (ver A1).

## Verificações pedidas

### Edição de piscina

- **Responsável preservado.** `PiscinaRepository.GetById` projeta `UsuarioPiscina` a partir de `u.Usuario`. `PiscinaService.Update` (linhas 151-163) repassa esse Id e o repositório o grava (linha 183). O Id do editor não entra no fluxo.
- **`UsuarioPiscina` não vem nulo em dados íntegros.** `UsuarioId` é obrigatório e tem FK. `Usuario` não implementa `IBelongsToLocal` e não tem filtro global. A `InvalidOperationException` das linhas 153-155 é só defensiva; se ocorresse, viraria 500.
- **Responsável que saiu do Local:** continua preservado, porque a consulta não depende de `UsuarioLocal`.
- **SuperAdmin como editor:** com Local ativo, só acessa piscinas desse Local; sem Local ativo, acessa todas. Nos dois casos o responsável é mantido.
- **Local preservado.** `PiscinaRepository.Update` altera a entidade carregada e não toca em `LocalId`. O contexto só define `LocalId` em entidades novas.
- **Tenant.** `GetById` e `FindAsync` respeitam o filtro global; piscina de outro Local resulta em 404.

### Criação de piscina

- `GetUserId()` lança `UnauthorizedAccessException` sem a claim, e o controller devolve 401. Na prática, `OnTokenValidated` já recusa token sem Id, com Id malformado ou de usuário inexistente.
- Nenhum consumidor ainda envia ou espera `UsuarioId` em piscinas: front, `Piscina.http` e `Docs/` conferidos. Não há coleção Postman, Insomnia ou Bruno versionada.
- Um front antigo aberto no navegador continua funcionando, porque a API ignora o campo extra. O inverso falha: front novo com API antiga recebe 400 até o deploy da API terminar, já que os dois deploys são independentes.

### Remoções no front

- Sem referência restante a `useUsuariosSelecionaveis`, `VIEW_USUARIO_SELETOR`, `PERMISSIONS.GERAL`, `qk.usuarios` ou `contagemInventario`.
- Acesso dinâmico: `USER_PERMISSIONS` percorre `Object.values(PERMISSIONS)`, então a remoção de `GERAL` não quebra nada. O menu não a usava.
- Nenhuma invalidação de query usava a chave `["usuarios"]`; a tela de usuários não usa TanStack Query para essa lista.
- `usuarioId` saiu de `fromApiPiscina`, e nenhum código lia esse campo de piscina. A coluna "Responsável" lê `usuario`, que continua mapeado.

### Extração da D5

- Comparação automática, ignorando indentação, entre o bloco removido de `Program.cs` e `RateLimitConfig.cs`: as únicas diferenças são a estrutura da classe e dos métodos e a troca de `builder.Services` e `builder.Environment` por parâmetros.
- Limites, janelas, chaves, `ForwardLimit`, listas vazias e código 429 são idênticos.
- O pipeline não mudou: `UseForwardedHeaders`, `UseCors`, `UseRateLimiter`, `UseAuthentication`, `UseAuthorization`.

### Demais itens

- **D3:** só o texto do 403 mudou (`UsuarioLocalService.cs:291`); a regra é a mesma. A orientação agora condiz com `CriarConvite`, que recusa e-mail já cadastrado.
- **D4:** `Microsoft.Bcl.Cryptography` resolvido em 10.0.16. `dotnet list package --vulnerable --include-transitive` não aponta pacote vulnerável.
- **Segredos:** nenhum no diff.

## Situação dos achados da r3

| Item | Situação |
|---|---|
| M1. `security_stamp` do usuário removido na troca | **Resolvido**, já em `main` (`UsuarioLocalService.cs:174-178`) |
| M2. 403 orientava um convite que não funciona | **Resolvido** quanto à mensagem; a restrição foi **aceita por decisão** |
| M3. Responsável passa a ser o usuário logado | **Aceito por decisão** |
| B1. `contagemInventario` sem uso no front | **Resolvido**; o endpoint da API permanece, conforme a decisão |
| B2. Chave `usuarios` em `Movimentacoes.jsx:390` | **Aberto**, cosmético |
| B3. Contagem de `throw` | Informativo, sem ação |
| Em aberto: seletor obrigatório em `Piscinas.jsx` | **Resolvido** |
| Em aberto: validação de `UsuarioId` em piscinas | **Resolvido**, o campo não existe mais |
| Da r2: rate limit e Render | **Aberto**, ver premissa P1 |
| Da r2: `Claude/Revisao.md` 45 e 49 | **Resolvido** |
| Da r2: `LocaisController.cs:105` responde 201 | **Aberto** (B6) |
| D1 da r3: vínculo de usuário já cadastrado | **Decidido**: regra mantida |
| D2 da r3: responsável é quem registra | **Decidido**: confirmado |
| D3 da r3: rotacionar os dois usuários | **Decidido** e implementado |
| D4 da r3: seletor em piscinas | **Decidido** e implementado |

A premissa P1 da r3 está confirmada: o Operador tem a política `Cadastrar`.

## Premissas não confirmadas

- **P1. O último valor de `X-Forwarded-For` é o IP do cliente.** Artigos do Render dizem que o tráfego passa pelo Cloudflare e depois pelo load balancer do Render, e o guia <https://render.com/articles/host-pocketbase-on-render> recomenda `CF-Connecting-IP`. O último valor pode, portanto, ser o IP de um proxy. Nesse caso, vários clientes dividiriam o mesmo limite de login e `AuditLogs` gravaria o IP do proxy.
  - Aguarda evidência do usuário, pela coluna `ipaddress` de `AuditLogs`.
  - Não é regressão: o código anterior ao PR #40 já usava o `ForwardLimit` padrão, que é 1.
  - Os comentários de `RateLimitConfig.cs:14-21` e `:40-43` tratam esse comportamento como fato e devem ser revistos quando houver resposta.
- **P2. A API só é alcançável pelo proxy do Render.** Não verificado.

## Builds

- **API**, `dotnet build --no-incremental`: passou, 0 erros e 4 avisos de nulidade em arquivos fora do diff (`PerfilPolicyProvider.cs:79-80`, `UsuarioService.cs:478` e `:483`).
- **Front**, `yarn install --frozen-lockfile && yarn build`: passou. Há apenas o aviso de chunk acima de 500 kB.

## Não verificado

- Testes automatizados e execução da API contra banco real. O comportamento de edição, criação e cascata foi confirmado por leitura.
- Uso das telas no navegador e `yarn lint`.
- Build da imagem Docker e versão do runtime .NET que ela entrega.
- Comportamento do proxy em produção.
