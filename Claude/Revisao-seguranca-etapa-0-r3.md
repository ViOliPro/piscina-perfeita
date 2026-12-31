# Revisão r3 das correções de segurança da etapa 0

Branch revisada: `origin/fix/seguranca-etapa-0`, commit `86aa853` ("Remove seletor de responsável; vínculo de usuário validado; 403 em UsuarioLocal"), empilhado sobre `8a22ea4`. Escopo deste relatório: o diff de `86aa853` (8 arquivos: 2 de API, 6 de front). Os achados de `8a22ea4` que continuam válidos aparecem como carregados da r2.

Revisão estática por leitura, mais build do front. O build da API não rodou (NuGet bloqueado).

## Resumo

- **Vínculo de usuário (`UsuarioLocalService`):** a regra `GarantirVinculoPermitidoParaAdministrador` está correta no caminho principal. Não há bypass via `dto.LocalId` (ignorado para Administrador), via vínculo pendente (`LocalId` nulo) nem via `Update` com o mesmo `UsuarioId`. O SuperAdmin continua livre.
- **Efeito colateral dessa regra:** um Administrador não consegue mais vincular um usuário existente que não compartilhe um Local que ele administra. A mensagem de 403 manda usar convite, mas o convite recusa e-mail já cadastrado. Isso é um beco sem saída (M2).
- **Troca de `UsuarioId` no `Update`:** o usuário removido do vínculo não tem o `security_stamp` rotacionado e mantém acesso ao Local pelo claim `perfil` do JWT por até 1h (M1).
- **Onboarding (convite e cadastro direto):** nenhum dos dois caminhos foi alterado por este commit, e ambos continuam funcionando para e-mail novo.
- **403 em `UsuariosLocaisController`:** 7 actions, 7 `catch (PermissaoNegadaException)` antes de `catch (UnauthorizedAccessException)`. Ordem correta; nenhum endpoint de login/refresh foi tocado.
- **Front:** nenhum payload deste commit ainda envia `usuarioId` para estoque, análises e movimentações. Não sobraram imports ou variáveis sem uso nos arquivos alterados (verificado por busca; lint não roda, ver Build). As colunas "Responsável" lêem `usuario`, campo que o backend devolve.
- **Piscinas.jsx:** o seletor "Responsável" continua (item em aberto, não deste commit).
- **`contagemInventario` em `services.js`:** é código morto no front (sem chamadas).
- **Build:** `dotnet build` não restaurou (NU1301, 403 do proxy). `yarn install --frozen-lockfile && yarn build` passou. `yarn lint` não roda por falta de `eslint.config` (pré-existente).

## Achados

### Alta

Nenhum achado de severidade alta neste commit.

### Média

**M1. `Update` com troca de `UsuarioId` não rotaciona o `security_stamp` do usuário removido**
- `PiscinaPerfeita.Api/src/Service/UsuariosLocal/UsuarioLocalService.cs` linhas 138–143 (regra nova no `Update`) e 167–169 (rotação só para `dto.UsuarioId`, e só se `perfilMudou`).
- O `Delete` rotaciona o usuário removido (linha 190). O `Update` não faz isso para o usuário antigo.
- `Authorization/PerfilHandler.cs` linhas 21–25 decidem o acesso pelo claim `perfil` do JWT, sem consultar o banco. Então o usuário antigo continua com o perfil no Local até o token expirar (até 1h).
- Não é regressão deste commit: trocar o usuário de um vínculo já era possível. O commit passou a validar o destino, mas não cobriu a origem.
- Ação sugerida: quando `dto.UsuarioId != usuario.UsuarioId`, rotacionar o `security_stamp` dos dois usuários.

**M2. Mensagem de 403 aponta para um caminho que não aceita o usuário**
- `UsuarioLocalService.cs` linhas 258–283 (`GarantirVinculoPermitidoParaAdministrador`), mensagem na linha 280: "Só é possível vincular diretamente um usuário que já faz parte de outro Local seu. Para incluir um usuário novo, envie um convite."
- `Service/Usuarios/UsuarioService.cs` linhas 496–498 (`CriarConvite`): se o e-mail já existe, lança `InvalidOperationException("Já existe um usuário com este e-mail.")`.
- Resultado: para um usuário já cadastrado que não compartilha Local com o Administrador (inclusive o vínculo pendente criado pelo SuperAdmin), o Administrador recebe 403 e a sugestão de convite não funciona. Só o SuperAdmin consegue vincular esse usuário.
- A lista de usuários da tela também não mostra esse caso: `UsuarioService.cs` linha 63 (`FilterRoleUsuario(localId)`) só retorna usuários do Local ativo. Pela UI, o Administrador só vincula quem já está no seu Local, e nesse caso o `Create` já falha com "Este usuário já está cadastrado neste local".
- Comportamento funcional, não de segurança: a regra é mais restrita que antes e o fluxo para usuário existente ficou sem saída. Precisa de decisão (D1).

**M3. Front deixou de enviar `usuarioId`; backend passou a atribuir ao usuário logado**
- Remoção em `Estoque.jsx`, `Analises.jsx`, `Movimentacoes.jsx`, `config/mappers.js` (linhas 184–190 não mudam; as de análise, estoque e movimentação saem), `config/services.js` linhas 426–433.
- O backend já ignorava o campo desde `8a22ea4` (`AnaliseRequestDto`, `EstoqueRequestDto`, `ContagemInventarioRequestDto` perderam `UsuarioId`). Não há 400, porque o campo não era `[Required]`.
- Efeito: todo registro de estoque, análise e movimentação passa a ser do usuário logado. Em edição de estoque, `EstoqueService.cs` linhas 144 e 167 gravam `_user.GetUserId()`, ou seja, o editor vira o responsável.
- Este commit não registra essa mudança de comportamento. Precisa de decisão (D2).

### Baixa

**B1. `contagemInventario` em `services.js` é código morto no front**
- `PiscinaPerfeita.Front/src/config/services.js` linhas 426–433. Busca no `src/` retorna só a definição; não há chamadas.
- O endpoint existe: `MovimentacoesController.cs` linha 164 (`contagem-inventario`).
- A assinatura mudou neste commit para `(depositoId, itens)`, então qualquer chamada antiga com três argumentos passaria o `itens` na posição errada. Como não há chamadas, não quebra hoje.
- Sugestão: remover o wrapper ou manter com um comentário, a critério do time.

**B2. Rótulo de coluna em `Movimentacoes.jsx`**
- Linha 390: `key: "usuarios"` (plural), mas a renderização lê `r.usuario`. Cosmético.

**B3. Contagem de throws**
- `UsuarioLocalService.cs` tem 5 `throw new PermissaoNegadaException` (linhas 206, 211, 244, 280, 289). Quatro foram convertidos de `UnauthorizedAccessException` neste commit (206, 211, 244, 289); a linha 280 é nova.

## Verificado e OK

- **Create (`UsuarioLocalService.cs` linha 93):** SuperAdmin retorna cedo. Administrador: `dto.LocalId` é ignorado (`GarantirPodeGerenciarNoLocal` devolve o Local ativo). A regra exige que o alvo tenha vínculo ativo com um Local `!= localId` no qual o logado é `Administrador` (consulta no banco, `GetAllByUserId`). Vínculo com `LocalId` nulo não conta (`HasValue`). Correto.
- **Update com mesmo `UsuarioId`:** a regra é pulada, mas `GarantirPodeGerenciarVinculo` (linhas 225–237) só deixa o Administrador mexer em vínculos do próprio Local (`usuario.LocalId == usuarioLogado.LocalId`). `localId` é sempre o Local ativo. Não há como vincular a outro Local por esse caminho.
- **Update com `UsuarioId` diferente:** a regra é aplicada ao novo alvo (M1 trata a origem).
- **Mensagem de 403:** coerente com a regra (ver M2 sobre o convite).
- **Convite (`UsuarioService.CriarConvite`, linhas 493–560):** não alterado. Administrador: `LocalId` = Local ativo, `Perfil` = `dto.Perfil ?? Visualizador`. Não é afetado pela regra nova. Funciona para e-mail novo.
- **Cadastro direto (`UsuarioService.Create`, linhas 95–130, e `CriarUsuarioLocal`):** não alterado e não passa por `UsuarioLocalService`. Administrador cria o usuário já no próprio Local. Funciona para e-mail novo. Correto que a regra não se aplique aqui, pois o usuário não existia.
- **Usuário final:** nenhuma mudança para quem é criado novo. Para quem já existe, a única via de vínculo do Administrador deixou de funcionar fora de Local compartilhado (M2).
- **Ordem dos catch em `UsuariosLocaisController`:** 7 `catch (PermissaoNegadaException)` e 7 `catch (UnauthorizedAccessException)`, sempre nessa ordem em cada action. Inverter geraria erro de compilação (CS0160), então a ordem está certa. `KeyNotFoundException` vem antes em `GetById`, `Create`, `Update` e `Delete`.
- **401 → 403:** o `services.js` (linhas 123–131) tenta refresh em 401. Com 403, não há refresh; a mensagem é exibida. É uma melhoria: negação de permissão não dispara renovação de sessão.
- **Login e refresh:** o commit não toca `AccountController.cs`, `Service/Account/`, `Helpers/Authenticated` nem `Program.cs`. Verificado pelo `git show --stat`.
- **Consumidores de `ILocalService`:** não relevantes a este commit (só o `LocaisController`, já coberto na r2).
- **Front, imports e variáveis:** em `Estoque.jsx`, `Analises.jsx` e `Movimentacoes.jsx` saíram `useUsuariosSelecionaveis`, `usuarios`, `podeVerUsuario` e `podeMostrar`, sem resíduos (busca no `src/`). `inputStyle` e `FormField` continuam em uso.
- **Colunas "Responsável":** `Analises.jsx` linhas 300–302 leem `r.usuario?.nome`; `AnaliseResponseDto.cs` linha 25 devolve `Usuario` (`NomeIdDto`). `Movimentacoes.jsx` linha 392 lê `r.usuario?.nome`; `MovimentacaoEstoqueResponseDto.cs` linha 27 devolve `Usuario`. `fromApiAnalise` (`mappers.js` linha 328) e `fromApiMovimentacao` (linha 575) mapeiam `usuario`. `Estoque.jsx` não tem coluna "Responsável" (busca sem resultado).
- **Permissions.js:** `VIEW_USUARIO_SELETOR` continua definido e é usado só por `useUsuariosSelecionaveis`, que hoje é usado só em `Piscinas.jsx`. Comentário atualizado.
- **Build do front:** `yarn install --frozen-lockfile` e `yarn build` passaram (`built in 4.24s`). Avisos: peer dependency de `@vitejs/plugin-basic-ssl` e chunks acima de 500 kB (pré-existentes).

## Itens em aberto (não são deste commit)

- **Piscinas.jsx (linhas 30, 49, 89):** o seletor "Responsável *" continua obrigatório. Para quem não vê usuários, `usuarios` é `[]` e o `select` fica sem opções, com `required`. O payload envia `usuarioId: null`, que vira `Guid.Empty` em `PiscinaRequestDto.UsuarioId` (não nulável). `PiscinaService.Create` (linha 90) então falha com "usuario não existe". Não verificado se o perfil Operador tem a política `Cadastrar` (`PiscinasController` linha 85); se tiver, a criação de piscina por Operador está quebrada. Pré-existente.
- **Piscinas: `UsuarioId` e validação de vínculo:** `PiscinaService.Create` valida só que o usuário existe globalmente (r2, M2, Baixa). `Piscina` é `IBelongsToLocal` e o `LocalId` é sobrescrito pelo Local ativo, então não há vazamento entre Locais.

## Carregados da r2 (ainda válidos, fora deste commit)

- **Rate limit (`Program.cs`):** depende de o Render acrescentar o IP do cliente ao fim de `X-Forwarded-For` (P1 da r2). Não revisado neste commit.
- **`Claude/Revisao.md` linhas 45 e 49:** ainda citam `Proxy:KnownProxies` (B2 da r2).
- **`LocaisController.cs` linha 105:** `Update` responde `CreatedAtAction` (201). Pré-existente.
- **`Locais.jsx`:** a correção da r2 (M1, botão de edição só para SuperAdmin) continua válida.

## Premissas não confirmadas

- **P1.** Que Operador tem a política `Cadastrar` (afeta a gravidade do item de Piscinas). Não verificado no `Authorization/Policies.cs`.
- **P2.** Que a troca de `UsuarioId` no `Update` seja só uma operação de API. A UI (`Usuarios.jsx` linhas 344 e 364) sempre envia o mesmo `usuario.id` do vínculo; então M1 só é alcançável por API direta. Confirmado na leitura, não por teste.
- **P3.** Que o caso "usuário existente sem Local compartilhado" seja um uso real. Se não for, M2 vira Baixa.
- **P4.** Que o `security_stamp` seja a única forma de invalidar o JWT antigo. Não foi testado.

## Build e testes

- **API (`dotnet build` em `PiscinaPerfeita.Api/src`):** **não compilou.** `dotnet restore` falhou com `NU1301` (20 conexões recusadas pelo proxy para `api.nuget.org`, 403). Não foi possível verificar compilação. Verificação por leitura, incluindo contagem de catch e ordem.
- **Front (`yarn install --frozen-lockfile && yarn build`):** **passou.**
- **Front (`yarn lint`):** **não roda.** ESLint 9 não encontra `eslint.config.js` no repositório (pré-existente). Não houve lint do front neste commit.
- **Testes automatizados:** não executados. O repositório não tem projeto de testes na branch revisada (o commit `ce61e2a` da branch `test/seguranca-etapa-0` não está aqui), e o restore da API também bloqueia.

## Decisões que precisam de confirmação humana

- **D1 (M2).** Um Administrador deve poder vincular usuário já cadastrado que não compartilha Local com ele? Se não, a mensagem de 403 e o fluxo de convite precisam mudar (convite com usuário existente, ou fluxo só do SuperAdmin). Se sim, a regra precisa de outro critério.
- **D2 (M3).** O seletor "Responsável" some de estoque, análises e movimentações (decisão do usuário). Confirmar que o comportamento novo (responsável = quem registra, inclusive o editor em estoque) é o desejado.
- **D3 (M1).** Concordar em rotacionar o `security_stamp` do usuário removido em `Update` quando `UsuarioId` muda. Recomendação: sim.
- **D4 (Piscinas).** Manter ou remover o seletor "Responsável" em piscinas, e como tratar Operador (ver item em aberto).
