# Revisão final das correções de segurança da etapa 0

Revisão em duas rodadas:

- **Primeira:** `origin/main...1ab4361` (6 commits, 19 arquivos).
- **Segunda:** `1ab4361..a81f9ec` (2 commits, 5 arquivos), em que o IP do cliente passa a vir de `CF-Connecting-IP`. Ver a seção "Segunda rodada".

Revisão por leitura do código, com build da API e do front. O revisor não executou a suíte de testes automatizados.

## Resumo

Nenhuma das duas rodadas introduz problema de severidade alta ou média. Há quatro achados baixos: B1 e B2 na primeira rodada, B9 e B10 na segunda. A correção do IP do cliente está correta no código, mas **ainda não foi confirmada em produção**.

Fora do diff, há dois problemas pré-existentes relevantes:

- **A1 (alta):** excluir um usuário apaga as piscinas pelas quais ele responde, inclusive em outros Locais. Adiado pelo usuário para a próxima etapa.
- **M1 (média):** editar um vínculo permite duplicar o vínculo de um usuário no mesmo Local.

## Segunda rodada: IP do cliente por `CF-Connecting-IP`

Motivo da mudança: nos `AuditLogs` de produção, os eventos de login só tinham IPs `10.x`. Isso refutou a premissa de que o último valor de `X-Forwarded-For` seria o IP do cliente.

### Achados (baixa)

**B9. Com IPv6, o limite por endereço pode ser contornado**
- `RateLimitConfig.cs:63` e `:81` usam o endereço completo como chave. Em IPv6, um cliente costuma ter um /64 inteiro e pode trocar de endereço a cada requisição. No teste local, 7 requisições de endereços do mesmo /64 passaram, com limite de 5.
- Alcance atual pequeno: em 31/12/2026, os domínios `onrender.com` consultados não tinham registro AAAA. Passa a valer com domínio próprio ou Docker Compose acessível por IPv6.
- A chave por endereço é anterior a este diff. Sugestão: agrupar IPv6 por /64 quando houver acesso por IPv6.

**B10. O comentário trata uma inferência como fato**
- `RateLimitConfig.cs:16-17` e `Claude/Revisao.md:48` atribuem o `10.x` ao último valor de `X-Forwarded-For`. Os logs só mostram o `RemoteIpAddress` final, que também seria `10.x` se o header não chegasse.
- `RateLimitConfig.cs:47` afirma que a chave é "o IP real do cliente", sem a ressalva que existe em `Claude/Revisao.md`.
- Não muda a correção: nos dois casos, a origem anterior não servia.

### Comportamento do middleware

Verificado com a DLL compilada, num servidor local em modo Production usando os métodos reais `AddForwardedHeadersConfig` e `AddRateLimitConfig`:

| Requisição | Resultado |
|---|---|
| Sem `CF-Connecting-IP`, com ou sem `X-Forwarded-For` | IP da conexão |
| Só `X-Forwarded-Proto: https` | IP da conexão, esquema `https` |
| `CF-Connecting-IP` e `X-Forwarded-Proto` | os dois são aplicados |
| IPv6, com ou sem colchetes e porta | aceito |
| Vários valores, na mesma linha ou em duas | vale o último |
| Valor vazio ou inválido | IP da conexão; o esquema da mesma requisição também não é aplicado |
| Mesmo `CF-Connecting-IP`, `X-Forwarded-For` variando | 429 na 6ª requisição |
| `CF-Connecting-IP` diferentes | limites separados |

### É possível forjar o IP?

| Topologia | Conclusão |
|---|---|
| Render, acesso público | Não, segundo a documentação do [Render](https://render.com/articles/host-pocketbase-on-render) e do [Cloudflare](https://developers.cloudflare.com/support/troubleshooting/http-status-codes/cloudflare-1xxx-errors/error-1000/): requisição que já traga o header é recusada. O front é estático e chama a API pela URL pública. |
| Render, rede privada | Possível em tese, pois não passa pelo Cloudflare. Não se aplica ao plano `free` do `render.yaml`, que [não recebe tráfego privado](https://render.com/docs/free). Passa a valer se o plano mudar. |
| Docker Compose | Não. `header_up` sem prefixo substitui o valor recebido, e o Nginx do front repassa o header sem alterá-lo. API e front não publicam portas; só o Caddy. |
| Desenvolvimento local | Sim, porque nada sobrescreve o header. Sem impacto: o limite é 1000 por minuto. |

No Docker Compose, se houver outro proxy ou Cloudflare na frente do Caddy, `{remote_host}` será o IP desse proxy, e os clientes dividirão o mesmo limite.

### Demais verificações

- Nada mais no código da API depende de `X-Forwarded-For`. O Nginx do front ainda o envia, junto com `X-Real-IP`, mas a API ignora ambos.
- `AuditService.cs:74` grava o mesmo IP usado no limite. A remoção da leitura direta de `X-Forwarded-For` é correta: ela só agia sem IP de conexão e aceitava um valor forjável.
- A ordem dos middlewares e os limites não mudaram.
- `Claude/Revisao.md` diz que falta confirmar em produção. `Docs/Documentacao Tecnica.md:73` descreve o código corretamente.

## Achados introduzidos na primeira rodada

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
- **Decisão do usuário:** adiado para a próxima etapa, com exclusão lógica (soft delete). Até lá, o risco continua em produção; convém não excluir usuários que respondam por piscinas ou que tenham vínculo com mais de um Local.
- Confirmado por leitura; não reproduzido em banco.

### Média

**M1. `UsuarioLocalService.Update` aceita vínculo duplicado**
- `Create` recusa um segundo vínculo do mesmo usuário no mesmo Local (`UsuarioLocalService.cs:89-91`). `Update` não faz essa checagem ao trocar `UsuarioId` ou `LocalId`, e não há índice único em `UsuariosLocal`, só índices simples. Confirmado também pelo testador.
- Impacto: o usuário pode ter dois vínculos, com perfis diferentes, no mesmo Local. `UsuarioLocalRepository.Vinculo` (linhas 53-58) usa `FirstOrDefaultAsync` sem ordenação, então o vínculo considerado fica indefinido. Remover um deles não tira o acesso.
- Alcance: SuperAdmin, ou Administrador que administra outro Local do mesmo usuário. A tela envia sempre o mesmo usuário.
- Sugestão: repetir a checagem de `Create`, ignorando o próprio vínculo, e criar índice único em (`UsuarioId`, `LocalId`) depois de verificar duplicatas existentes.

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

Vale para o commit `1ab4361`. A segunda rodada mudou depois, de propósito, a origem do IP.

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
| Da r2: rate limit e Render | **Corrigido no código** na segunda rodada; falta confirmar em produção (P1) |
| Da r2: `Claude/Revisao.md` 45 e 49 | **Resolvido** |
| Da r2: `LocaisController.cs:105` responde 201 | **Aberto** (B6) |
| D1 da r3: vínculo de usuário já cadastrado | **Decidido**: regra mantida |
| D2 da r3: responsável é quem registra | **Decidido**: confirmado |
| D3 da r3: rotacionar os dois usuários | **Decidido** e implementado |
| D4 da r3: seletor em piscinas | **Decidido** e implementado |

A premissa P1 da r3 está confirmada: o Operador tem a política `Cadastrar`.

## Premissas não confirmadas

- **P1. `CF-Connecting-IP` chega à API com o IP do cliente em produção.** Tem apoio na documentação do Render e do Cloudflare, mas não foi observado neste serviço.
  - Para confirmar após o deploy: os novos eventos de login em `AuditLogs` devem trazer IP público na coluna `ipaddress`, não `10.x`.
  - Se o header não chegar, vale o IP da conexão, e o limite continua sem separar os clientes corretamente.
- **P2. Todo acesso público à API no Render passa pelo Cloudflare.** Consta na documentação; não testado neste serviço.

## Builds

- **API**, `dotnet build --no-incremental`: passou nas duas rodadas, 0 erros e 4 avisos de nulidade em arquivos fora do diff (`PerfilPolicyProvider.cs:79-80`, `UsuarioService.cs:478` e `:483`).
- **Front**, `yarn install --frozen-lockfile && yarn build`: passou na primeira rodada; a segunda não alterou o front. Há apenas o aviso de chunk acima de 500 kB.

## Não verificado

- Testes automatizados e execução da API contra banco real. O comportamento de edição, criação e cascata foi confirmado por leitura.
- Uso das telas no navegador e `yarn lint`.
- Build da imagem Docker e versão do runtime .NET que ela entrega.
- Comportamento do proxy em produção.
- Caddy e Nginx em execução, porque o Docker não estava ativo. A análise do Docker Compose foi por leitura da configuração.
