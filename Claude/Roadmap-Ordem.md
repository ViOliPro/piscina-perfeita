# Roadmap — ordem das mudanças

Ordem pensada por dependência: primeiro o que é risco de segurança, depois a base de testes e as regras que o motor vai usar, e só então o motor e a IA. Cada etapa diz o que precisa estar pronto antes. Detalhes de cada achado estão em `Claude/Revisao.md`.

## Etapa 0 — Correções de segurança (concluída)

**Concluída em 31/12/2026.** Os quatro itens estão em `main`, com testes. O rate limit foi confirmado em produção no mesmo dia: os logins após o deploy foram gravados na auditoria com o IP público do cliente, não mais com IP interno do Render. Os textos abaixo descrevem a situação antes da correção.

Podem ser feitas em paralelo, cada uma pequena e independente.

1. **Alterar e excluir Local restrito ao SuperAdmin** (`LocalService`, `GarantirSuperAdmin`). Hoje qualquer Administrador de qualquer Local consegue alterar e excluir outro Local.
2. **Listagem de usuários restrita a Administrador** (`UsuariosController`, troca de `Listar` por `GerenciarUsuario`). Hoje o Visualizador lê e-mail e CPF.
3. **Rate limit sem confiar em `X-Forwarded-For` de qualquer origem** (`Program.cs`). Hoje o limite de login pode ser contornado.
4. **Remover `UsuarioId` do DTO de aplicação** (`AplicacaoProdutoRequestDto`). Hoje a aplicação pode ser atribuída a outro usuário.

**Pronto quando:** cada ponto tem um teste que comprova o bloqueio.

## Etapa 1 — Base de testes e definição das regras

Pré-requisito para mexer em estoque e no motor.

5. **Criar projeto de testes no backend** (xUnit) e cobrir `CalculadoraEstoque`, `ConversorUnidade` e as políticas de `PerfilPolicyProvider`.
6. **Confirmar com você as regras pendentes:**
   - faixas ideais de pH e cloro (código: pH 7,2 a 7,8 e cloro 1,0 a 3,0; especificação: alertas em pH < 7,0 ou > 7,8 e cloro < 1,0 ou > 5,0);
   - fator de conversão de `cx` e `sc` para `un` (hoje é 1:1, o que está errado se a caixa tem várias unidades);
   - regra do consumo do hidrômetro (ver etapa 3).

**Pronto quando:** as regras estão documentadas em `Docs/` e os testes passam.

## Etapa 2 — Estoque consistente

Antes do motor, porque o motor vai dar baixa no estoque.

7. **Controle de concorrência no estoque** (`xmin` no PostgreSQL ou débito atômico). Vale para aplicações, movimentações e inventário.
8. **Fator de conversão cadastrado por produto** para unidades de contagem (caixa, saco), substituindo o fator fixo de 1.
9. **Uso de produtos sem soma cega** (`ObterUsoProdutos`): unidades incompatíveis devem aparecer sinalizadas, não somadas como número bruto.
10. **Uma única fonte para faixas ideais:** remover a cópia `ANALISE_FAIXAS` do front e migrar os 4 componentes que ainda usam a cópia local.
10a. **Validar os mappers do front:** revisar `PiscinaPerfeita.Front/src/config/mappers.js` e remover dos payloads os atributos que o backend não usa. O caso já conhecido é `usuarioId` enviado em Estoque, Análises, Movimentações e Contagem, depois da remoção do seletor de responsável (decisão 2 da revisão r2). Para cada mapper, conferir o DTO do backend correspondente e registrar campos que são ignorados em silêncio.

**Pronto quando:** teste de concorrência com dois lançamentos simultâneos não deixa saldo negativo.

## Etapa 3 — Hidrômetro: consumo por período

11. **Consumo do mês pela diferença entre leituras.** Hoje `MapearComConsumo` calcula o consumo de cada leitura em relação à anterior, e o `ConsumoPeriodo` é a soma desses valores. Na prática, a soma de um mês já dá a diferença entre a última leitura do mês e a última leitura do mês anterior, então o total do mês já está próximo do correto. O que muda com a sua proposta é a regra de borda:
    - **Sua proposta** (última leitura do mês − primeira leitura do mês): ignora o consumo entre a última leitura do mês anterior e a primeira deste mês.
    - **Regra atual** (soma das diferências consecutivas): inclui esse intervalo.

    Preciso que você escolha qual regra quer. Eu recomendo manter a regra atual para o total e usar a sua para mostrar o "consumo do intervalo lançado", caso as leituras tenham falhas.
12. **Média por dia** e não por leitura: `ConsumoMedio` hoje é média das leituras, o que depende da frequência de lançamento.
13. **Ajuste no dashboard** para mostrar o consumo mensal.

**Pronto quando:** testes cobrem mês sem leitura, primeiro mês do histórico e leitura corrigida.

## Etapa 4 — Motor de recomendação (análise → ações)

Primeiro versão somente de sugestão, sem gravar nada.

14. **Cadastro de produtos químicos com propriedades:** qual parâmetro ele altera (pH, cloro, alcalinidade, dureza), o efeito por unidade de dose, concentração e unidade de medida. Os dados precisam de validação de um técnico de piscinas antes de entrarem em produção.
15. **Cálculo de necessidade:** a partir da última análise, do volume da piscina (`VolumeLitros`, já existe) e das faixas ideais, calcular o que falta e a dose estimada de cada produto. Isso é regra determinística, não IA.
16. **Tela de recomendação** na análise: mostra os parâmetros fora da faixa, os produtos sugeridos, a dose e o estoque disponível no depósito.
17. **Sugestão de compra** quando o estoque do produto recomendado não for suficiente. Liga com a lógica de `EstoqueIdeal` que já existe.

**Pronto quando:** para um conjunto de análises de referência, o motor devolve a mesma sugestão que um técnico daria.

## Etapa 5 — Motor de aplicação

18. **Aplicar a recomendação com um clique:** a sugestão vira uma aplicação via `AplicacaoProdutoService` (que já dá baixa no estoque), sempre após confirmação do usuário.
19. **Histórico de decisão:** guardar qual análise gerou qual recomendação e qual aplicação foi feita, para auditoria e para medir se a recomendação funcionou (análise seguinte).
20. **Recalcular após a aplicação** e avisar quando a análise seguinte ainda estiver fora da faixa.

**Pronto quando:** o ciclo análise → recomendação → aplicação → nova análise fica registrado do início ao fim.

## Etapa 6 — Conversa com IA

Só começa depois da etapa 5, porque a IA precisa de um motor confiável para chamar.

21. **Extração estruturada:** a IA transforma a conversa em dados (análise com parâmetros, aplicação com produto, piscina, dose e depósito). Ela não calcula dose.
22. **Confirmação antes de gravar:** a IA mostra o resumo e só lança após um "sim" explícito do usuário. Nada é gravado por inferência.
23. **Cálculo e sugestão pelo motor da etapa 4:** a IA chama o motor determinístico e apresenta o resultado. Se o motor não tiver o produto ou a dose, a IA pergunta, em vez de chutar.
24. **Limites e registro:** a IA só acessa a piscina e o Local do usuário autenticado, e cada lançamento feito pela conversa fica marcado como origem "IA" na auditoria.

**Pronto quando:** uma conversa de teste com análise, sugestão e aplicação termina com registros corretos e confirmados.

## Observações

- **Segurança química:** o motor sugere dose, não substitui técnico. Doses e combinações de produtos precisam de validação antes do uso em produção, e a interface deve avisar isso.
- **Deploy:** cada etapa que mexe em `PiscinaPerfeita.Api/` ou `PiscinaPerfeita.Front/` dispara deploy no Render ao ir para `main`. Vale agrupar as mudanças de cada etapa.
- **Roadmap do projeto:** as versões 1.4.2 a 1.4.4 em `Roadmap.md` ainda estão pendentes e podem ser absorvidas nestas etapas.
