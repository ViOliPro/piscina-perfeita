# Revisão da exclusão lógica de usuário

Diff revisado: `origin/main...fix/exclusao-usuario`, commit `53244d6` (8 commits).

## Resumo

A exclusão lógica está correta no fluxo principal: a conta desativada não entra, o histórico é preservado e o Administrador só remove o vínculo com o próprio Local. O diff não introduz problema alto, mas há três médios a resolver antes do merge (M1 a M3).

A revisão também confirmou dois problemas **altos pré-existentes**: editar "Meu perfil" apaga a senha (A1), e o Administrador consegue trocar a senha de contas que também acessam outros Locais (A2).

## Achados do diff

### Média

**M1. Convite pendente sobrevive à desativação da conta**
- `UsuarioService.DesativarConta` (linhas 246-254) invalida vínculos, sessões e links de senha, mas não `ConviteTokens`. A desativação libera o e-mail, e a única barreira de `CompletarConvite` (linhas 670-672) é o e-mail já estar em uso.
- Cenário: Ana recebe dois convites, porque o primeiro foi reenviado, e usa um. O SuperAdmin desativa a conta dentro de 48h. Ana abre o outro link, ou entra com Google (`CompletarConviteGoogleAsync`), e volta a ter acesso ao Local com uma conta nova.
- Os convites **emitidos** pela conta desativada também continuam válidos, inclusive os de papel SuperAdmin.
- O e-mail permanece em `ConviteTokens` sem prazo. `Documentacao Tecnica.md:88` admite isso, mas a política de privacidade, ao listar o que é mantido, não.
- Correção: na mesma transação, antes de anonimizar, apagar os convites destinados ao e-mail da conta e invalidar os pendentes criados por ela.

**M2. Durante o deploy, a tela nova pode acionar a exclusão física antiga**
- API e front são publicados por workflows separados. Se o front novo entrar antes, o Administrador lê "A conta da pessoa e o acesso dela a outros locais não mudam" (`Usuarios.jsx`, `handleDelete`), mas a API antiga apaga o usuário e, em cascata, piscinas e histórico.
- A janela é curta, mas a perda é irreversível.
- Correção: publicar a API primeiro, confirmar que está no ar e só então publicar o front. Se tudo for no mesmo merge, ninguém deve excluir usuários até a API terminar.
- Efeito colateral dessa ordem: até o front novo entrar, quem fizer login será levado a aceitar a versão 1.1 vendo o texto antigo da política. Convém publicar em horário sem uso.

**M3. A política omite dados coletados, e o novo aceite será pedido sobre esse texto**
- O CPF é coletado no cadastro e no convite, mas não consta da lista de dados (`Politica de Privacidade.md`, seção 3.1, e `PoliticaDePrivacidadePage.jsx`). A mesma política diz, na seção 7, que ele é apagado.
- Também faltam o login com Google e o e-mail mantido em `ConviteTokens` (M1).
- A omissão do CPF é anterior ao diff. Corrigir depois da publicação pode exigir outra versão e outro aceite de todos.
- Correção: completar os textos antes de publicar a versão 1.1.

### Baixa

- **B1. Corrida entre a desativação e uma edição.** `UsuarioRepository.Update` (linhas 107-125) lê a conta ativa e depois grava só por Id. Se a desativação for confirmada nesse intervalo, o nome, o e-mail ou a senha alterados voltam ao registro desativado. O mesmo vale para um vínculo criado logo após a checagem de `UsuarioLocalService`. Não há retorno de acesso, porque `ExcluidoEm` continua preenchido. Correção: `ExecuteUpdate` com `ExcluidoEm == null` no `WHERE`.
- **B2. Conta sem vínculo recebe 500.** Depois de "Remover do local", quem não tem outro Local recebe 500 em `refresh` e no login Google. `ResolverVinculoPadraoAsync` lança `KeyNotFoundException`, que `AccountController.Refresh` (linhas 265-278) e `GoogleLogin` não tratam. O login por senha responde com a mensagem correta. O front trata a falha do `refresh` como sessão expirada.
- **B3. Remoção por engano só é desfeita pelo SuperAdmin.** O convite recusa e-mail já cadastrado, e o vínculo direto exige outro Local em comum. Decorre das decisões tomadas, mas a confirmação na tela não avisa.
- **B4. Textos sobre auditoria imprecisos.** A política fala em registro das "tentativas de login", mas o login com Google não é auditado (`GoogleAuthService`). `AuditLogsController` e `Documentacao Tecnica.md` (3.4) dizem que a consulta expõe o navegador, que não está na resposta.
- **B5. Reidentificação pela auditoria.** `AuditLogs` guarda `UsuarioId` e e-mail na mesma linha. Com `GET /api/audit-logs?usuarioId=`, um Administrador pode ligar "Usuário removido" ao e-mail antigo, por exemplo nos eventos de troca de Local. A política informa a retenção, mas o termo "anonimização" é mais forte que o efeito real.
- **B6. Falha de conexão no commit.** Se o banco confirmar a transação e a resposta se perder, a nova tentativa não encontra a conta ativa e devolve 404. A conta fica desativada, mas sem registro de auditoria. Raro.

## Achados pré-existentes

### Alta

**A1. Editar "Meu perfil" apaga a senha**
- `UsuarioService.UpdateMyProfileAsync` (linhas 476-483) monta `Usuario` sem `SenhaHash`, e `UsuarioRepository.Update` (linha 115) grava o campo. O resultado é senha nula.
- Cenário: a pessoa corrige o próprio nome e salva. A sessão continua, mas no próximo login recebe "E-mail ou Senha incorretos". Só recupera por "esqueci a senha" ou pelo Google.
- Correção mínima: buscar `GetPasswordById(userId)` e preencher `SenhaHash` com o valor atual, como `UsuarioService.Update` já faz (linhas 155 e 175-177).
- Pelo mesmo caminho, o CPF informado é ignorado, porque o repositório não o grava.

**A2. Administrador pode assumir a conta de quem também acessa outro Local**
- `PUT /api/usuarios/{id}` aceita novo e-mail e nova senha. `GarantirUsuarioNoTenantAtual` só exige vínculo com o Local ativo, e a conta é global.
- Cenário: Bruno é Operador no Local A e Administrador no Local B. O Administrador de A define uma senha nova para Bruno, entra como ele e acessa o Local B.
- A proteção do Administrador Pai só vale quando o corpo traz `Role` (linha 166). Pela API, sem esse campo, a senha dele também pode ser trocada. O mesmo vale para um SuperAdmin que tenha vínculo no Local.
- Trocar a senha por essa rota não rotaciona o `security_stamp`.
- Contraria a intenção da decisão atual, de que o Administrador só afeta o próprio Local. Correção depende de decisão: restringir e-mail e senha ao próprio usuário e ao SuperAdmin.

### Média

**M4. O índice único de e-mail não existe nas migrations**
- O modelo declara `HasIndex(Email).IsUnique()`, e `ix_usuarios_email` consta do snapshot, mas nenhuma migration o cria. O script completo gerado por `dotnet ef migrations script` não o contém. `has-pending-model-changes` não acusa, porque compara só com o snapshot.
- `UsuarioService.Update` não verifica e-mail repetido. Dois cadastros podem ficar com o mesmo e-mail, e o login passa a usar um deles sem ordem definida.
- Correção: verificar duplicatas em produção e criar o índice em nova migration.

### Baixa

- **B7.** `UsuarioService.cs:328` e `:589`: negar a criação de SuperAdmin responde 400, não 403.
- **B8.** `GET /api/audit-logs` sem Local ativo no token responde 500: `GetLocalId` lança exceção antes do `Forbid()`.
- **B9.** Excluir um Local que ainda tenha vínculos falha, porque a FK de `UsuariosLocal` para `Locais` não tem cascata desde julho. Não muda com este diff.
- **B10.** A tela de alterar senha chama `PUT /usuarios/me/senha`, que não existe na API.

## Verificações pedidas

1. **Retorno de acesso.** Bloqueado em login por senha e Google, `refresh`, `SwitchLocal`, redefinição de senha, criação e edição de vínculo, "Meu perfil", aceite dos termos e validação do JWT. A exceção é M1. `UpdatePasswordResetToken` **não** ressuscita a conta: com o token já rastreado, `Update()` marca só o token, e `Usuario` permanece inalterado (verificado com o contexto real, sem banco).
2. **Alcance do Administrador na exclusão.** Só apaga vínculos do Local ativo, vindo do token. Usuário de outro Local resulta em 404. O Administrador Pai é protegido mesmo com vínculo duplicado ou inativo. O Administrador pode remover a si mesmo, se não for o Pai, e perde o acesso na hora. A rota de edição não tem o mesmo cuidado (A2).
3. **Transação e nova tentativa.** Corretas. `ExecuteUpdate` e `ExecuteDelete` participam da transação. `RotateSecurityStamp` e `RevokeAllByUsuario` gravam valores novos a cada tentativa, então a repetição volta a emitir o `UPDATE`. Ver B6.
4. **Histórico.** Piscinas, análises, estoques, aplicações e movimentações leem o usuário sem filtro e mostram "Usuário removido". Editar piscina cujo responsável foi desativado funciona e o mantém. As outras edições usam o usuário logado.
5. **Migration.** As cinco constraints têm os nomes existentes; `Up` e `Down` são completos. E-mail, CPF e senha aceitam nulo no banco. Excluir Piscina ou Local não passa por essas FKs, então o comportamento não muda (ver B9). Nenhum código apaga `Usuario` fisicamente. Atenção: depois de um `Down`, contas desativadas perdem a marca e voltam a aparecer nas listagens, ainda sem dados pessoais e sem senha.
6. **401 e 403.** Corretos em `GetById`, `Update` e `Delete`. Auditoria restrita a Administrador e SuperAdmin.
7. **Novo aceite.** Ninguém fica travado: o endpoint só exige sessão, as páginas legais abrem sem login e o bloqueio existe só no front. Sessões abertas só veem a tela na próxima renovação. Ver M2 sobre a ordem do deploy.
8. **Política.** Ver M3, B4 e B5. As demais afirmações novas correspondem ao código. Os eventos de login são gravados sem Local, então só o SuperAdmin os vê.
9. **"Meu perfil".** Confirmado em A1.

## Resultados

- **`dotnet build --no-incremental`:** passou, 0 erros e 4 avisos de nulidade já conhecidos.
- **`dotnet test`**, sem `ASPNETCORE_ENVIRONMENT`: 85 de 85. Nenhum desses testes cobre a nova exclusão.
- **`yarn build`:** passou.
- **`has-pending-model-changes`**, com conexão fictícia: sem mudanças pendentes (ver a limitação em M4).
- SQL de anonimização e remoção de vínculos conferido com conexão simulada.

## Não verificado

- Migration, transações, corridas e nova tentativa contra um PostgreSQL real.
- Se o índice de e-mail foi criado manualmente em produção.
- Telas no navegador.
- Ordem real de conclusão dos deploys no Render.
