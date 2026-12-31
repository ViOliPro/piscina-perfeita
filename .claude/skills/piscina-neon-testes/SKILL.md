---
name: piscina-neon-testes
description: Regras para consultar e testar no banco Neon do Piscina Perfeita sem expor dados pessoais nem alterar a produção. Use antes de qualquer consulta, teste de migration ou teste da API contra o Neon deste projeto.
---

# Testes no Neon — Piscina Perfeita

O banco de produção tem dados pessoais (nome, e-mail, CPF, IP, hash de senha). O que uma consulta devolve entra na conversa e não dá para desfazer. Por isso, produção é só leitura e sem dado pessoal, e todo teste roda em uma branch sem linhas copiadas.

## Escopo

- Use só o projeto Neon `piscina-perfeita`. A conta tem outros projetos: não os consulte nem altere.
- Passe sempre `project_id`. Em teste, passe também `branch_id`: **sem `branch_id`, o comando vai para a produção**.
- Os dados ficam no schema `"piscina-perfeita"`, com tabelas entre aspas (`"piscina-perfeita"."Usuarios"`) e colunas em minúsculas. A coluna da senha é `password`. `"__EFMigrationsHistory"` fica em `public`.

## Produção (branch `production`)

Permitido:

- Estrutura: `information_schema`, `pg_constraint`, `pg_indexes`, `"__EFMigrationsHistory"`.
- Agregados: `count`, `count(*) FILTER (...)`, `bool_or`.

Proibido, mesmo que pareça útil:

- `INSERT`, `UPDATE`, `DELETE`, DDL ou migration. Quem aplica migration em produção é a API, no deploy.
- `SELECT *`, ou trazer `nome`, `email`, `cpf`, `password`, `securitystamp`, IP, user agent, tokens ou texto livre de `"AuditLogs"`. Também não traga trechos, hashes ou versões mascaradas desses campos.
- Obter a connection string da produção.
- Criar branch com os dados da produção (sem `schema_only`).

Para responder "quem?", responda "quantos?". Se for mesmo preciso identificar uma pessoa, entregue a consulta ao usuário para ele rodar no painel do Neon.

## Branch de teste

1. Crie com `create_branch`, `schema_only: true` e nome `teste-<assunto>`. O plano não aceita mudar o tempo de suspensão.
2. Antes de usar, confirme que está vazia: `SELECT count(*)` em `"Usuarios"` e `"AuditLogs"` tem de dar 0. Se não der, pare.
3. O histórico de migrations vem vazio. Copie as linhas de `"__EFMigrationsHistory"` da produção; sem isso a API tenta criar tudo do zero e falha.
4. Use só dados fictícios, com e-mails `@example.com`.
5. Para conectar a API, crie um papel exclusivo na branch de teste. Não use a senha de `neondb_owner`, que pode ser a mesma da produção.

## API contra a branch de teste

- Passe a configuração por variáveis de ambiente só naquele processo. Nunca use `dotnet run`, que lê `launchSettings.json` e `appsettings.Development.json` e pode apontar para um banco real: execute a DLL compilada com `ASPNETCORE_ENVIRONMENT=Production`.
- Antes de iniciar, confira que o host da connection string é o endpoint da branch de teste, e não o da produção.
- Use `RESEND_API_KEY` vazia ou fictícia, para não enviar e-mail real, e uma `Jwt__Key` gerada na hora.
- Guarde connection string e chave só na pasta temporária da sessão. Não as escreva em arquivo do repositório, commit, relatório ou resposta.

## Ao terminar

- Encerre o processo da API que você iniciou e apague os arquivos temporários com credenciais.
- Peça ao usuário a confirmação para apagar a branch, com o nome dela. Só apague branch `teste-*` criada por você; nunca `production`.
- No relatório, informe a branch usada, o que foi testado com o resultado e o que ficou sem teste. Só números e dados fictícios.
