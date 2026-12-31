# Revisão da exclusão de usuário — segunda rodada

Escopo: `49d2196..dfea509` (7 commits). `53244d6` já havia sido revisado na primeira rodada. Relatório anterior: `Claude/Revisao-exclusao-usuario.md`.

## Resumo

O diff não introduz problema alto ou médio. As correções dos achados A1, A2, M1 e M3 da primeira rodada funcionam. Restam três achados baixos no diff.

Há dois problemas médios pré-existentes sobre o controle de contas pelo Administrador: a senha que ele define na criação continua conhecida por ele (M1), e ele pode rebaixar um SuperAdmin vinculado ao seu Local (M2). Os dois dependem de decisão.

## Achados introduzidos pelo diff

### Baixa

**B1. Convite enviado a um e-mail antigo da conta não é apagado**
- `UsuarioRepository.ApagarConvitesRecebidos` (linhas 191-203) compara só com o e-mail atual da conta.
- Cenário: Ana recebe dois convites em `ana@antigo`, usa um e troca o e-mail em "Meu perfil". O SuperAdmin desativa a conta dentro de 48h. O segundo link ainda vale e cria uma conta nova com acesso ao Local.
- Mesmo sem convite pendente, o registro com o e-mail antigo fica guardado. A política diz que ele é apagado quando a conta "desse e-mail" é excluída, o que não cobre esse caso.
- Correção possível: ao concluir um cadastro, apagar os outros convites do mesmo e-mail; ao trocar de e-mail, apagar os convites do antigo.

**B2. Remover um Administrador do Local não invalida os convites que ele emitiu**
- A invalidação foi incluída só em `DesativarConta`. `RemoverDoLocal` (`UsuarioService.cs`) não a faz, e `CompletarConvite` não verifica quem emitiu.
- Cenário: um Administrador que não é o Pai envia um convite ao próprio e-mail secundário. Depois de removido, usa o link em até 48h e volta ao Local com o perfil que escolheu.
- Correção: em `RemoverDoLocal`, invalidar os convites pendentes emitidos pela pessoa para aquele Local.

**B3. Erro do formulário reaparece na página depois de fechar o modal**
- `Usuarios.jsx:749` e `:757` fecham o modal sem limpar `error`, e a linha que exibe o erro na página volta a valer com o modal fechado.
- Cenário: salvar falha, a pessoa cancela, e a mensagem antiga passa a aparecer acima da lista. Só visual.
- Correção: chamar `setError(null)` ao fechar.

## Achados pré-existentes

### Média

**M1. O Administrador continua sabendo a senha que definiu na criação**
- `UsuarioService.Create` aceita a senha escolhida pelo Administrador, e "Cadastro completo (defino a senha)" é a opção padrão da tela (`Usuarios.jsx:57` e `:111`). Nada obriga a troca no primeiro acesso.
- Cenário: o Administrador do Local A cria a conta de Bruno. Mais tarde, o SuperAdmin vincula Bruno ao Local B. O Administrador de A entra com a senha que definiu e acessa o Local B.
- Quem usa Google pode nunca perceber que existe uma senha conhecida por outra pessoa.
- É o caminho que resta para o mesmo risco que `1641573` corrigiu. Correção, dependente de decisão: Administrador só cria por convite, ou a troca de senha passa a ser obrigatória no primeiro acesso.

**M2. O Administrador pode rebaixar um SuperAdmin vinculado ao seu Local**
- `ValidarPermissaoCadastro` impede só a promoção a SuperAdmin. `PUT /api/usuarios/{id}` com `Role` de usuário comum é aceito se o alvo tiver vínculo ativo no Local e não for o Administrador Pai.
- Cenário: um SuperAdmin foi vinculado ao Local como Operador. O Administrador envia `{"role": 1}` pela API com o Id dele. O papel global é perdido, e a sessão cai.
- A tela não lista SuperAdmins para o Administrador, mas o Id aparece, por exemplo, como responsável de uma piscina.
- Correção: só SuperAdmin altera uma conta cujo papel atual seja SuperAdmin.

### Baixa

- **B4. A busca por e-mail diferencia maiúsculas.** `GetByEmail` compara o texto exato. Se Bruno está cadastrado como `Bruno@x.com`, um Administrador consegue criar `bruno@x.com` com senha própria. O login com Google e o "Esqueci minha senha" podem então cair na conta nova. Não dá acesso à conta original.
- **B5. O CPF antigo ainda sai na API.** `GET /api/usuarios`, `GET /api/usuarios/{id}` e `/me` devolvem `Cpf`, e nenhuma tela o exibe. O Administrador pode ler o CPF de contas antigas sem necessidade. Sugestão: tirar o campo da resposta.
- **B6. Existência de conta em outro Local.** Em `UsuarioService.Update`, a checagem de papel (linhas 158-164) vem antes da de Local. Um Administrador que envie papel SuperAdmin recebe 400 para um Id existente em outro Local e 404 para um inexistente. Exige já conhecer o Id.
- **B7. A página da política é mais curta que o documento.** Faltam nela a base legal, o uso de prestadores técnicos e os cookies de sessão, presentes em `Docs/Politica de Privacidade.md`. É a página que a pessoa lê ao aceitar. Convém igualar antes de publicar a versão 1.1.

## Verificações pedidas

1. **Tomada de conta pelo Administrador.** Pelo `PUT`, está bloqueada para e-mail e senha.
   - **Criação e convite:** recusam e-mail já cadastrado, com a ressalva de B4.
   - **Redefinição de senha:** o link só vai para o e-mail da conta e não aparece na resposta.
   - **Vínculo:** não altera credenciais.
   - **Google:** só entra com e-mail verificado pelo Google.
   - Resta M1.
2. **`UsuarioService.Update`.** A comparação ignora maiúsculas e espaços nas pontas. O valor gravado é mantido no reenvio, sem trocar a grafia. Usuário de outro Local recebe 404 antes do 403 de e-mail e senha. Nada é gravado antes das checagens. A exceção de ordem é B6.
3. **"Meu perfil".** Nenhum campo se perde. O repositório altera a entidade carregada e grava só nome, e-mail, senha, papel e `security_stamp`. `LoginGoogle`, `UltimoLocalId`, termos e CPF não são tocados. O `security_stamp` só muda com a troca de e-mail. Conta sem senha continua sem senha e funciona. Se a conta for desativada no meio, a resposta é 404.
4. **Front.**
   - `usuarioLogado.userId` existe (`mappers.js`, `fromApiAuthUser`) e vem do mesmo Guid serializado que `initial.id`, então a comparação é válida, inclusive com o usuário em cache.
   - O erro aparece no modal (ver B3).
   - As chamadas de `completarConviteGoogle` usam a nova assinatura em toda a cadeia, e nenhum formulário envia CPF.
5. **Convites na desativação.** A ordem está correta: recebidos, emitidos e só então a anonimização, na mesma transação. O SQL gerado, conferido com conexão simulada, apaga pelo e-mail sem diferenciar maiúsculas e invalida só os emitidos e não usados. Uma nova tentativa da transação refaz tudo.
6. **Política.** As afirmações novas sobre Google, convites, CPF e auditoria correspondem ao código, salvo o e-mail antigo em B1. Esses trechos são iguais nas duas versões; as diferenças restantes estão em B7.

A API ignora o CPF enviado por um front antigo, então essa parte não depende da ordem do deploy. A recomendação da primeira rodada, de publicar a API antes do front, continua válida por causa da exclusão física na API antiga.

## Situação da primeira rodada

| Item | Situação |
|---|---|
| A1. "Meu perfil" apagava a senha | **Resolvido** |
| A2. Administrador trocava e-mail e senha de outra pessoa | **Resolvido** para e-mail e senha |
| M1. Convites após a desativação | **Resolvido**, com o resto em B1 |
| M2. Ordem do deploy | **Aberto**, cuidado operacional |
| M3. Política incompleta | **Resolvido** quanto a CPF, Google e convites |
| M4. Índice único de e-mail ausente nas migrations | **Aberto** |
| B3 e B4. Aviso na remoção e textos de auditoria | **Resolvidos** |
| B1, B2 e B5 a B10 | **Abertos** |

## Resultados

- **`dotnet build --no-incremental`:** passou, 0 erros e os 4 avisos já conhecidos.
- **`dotnet test`:** 85 de 85. Esta branch não tem testes das mudanças deste diff.
- **`yarn install --frozen-lockfile && yarn build`:** passou.
- **`has-pending-model-changes`**, com conexão fictícia: nada pendente.

## Não verificado

- Execução contra PostgreSQL real, inclusive a transação de desativação.
- Telas no navegador.
- Existência, em produção, de SuperAdmin vinculado a Local como em M2, ou de e-mails que só diferem por maiúsculas (B4).
