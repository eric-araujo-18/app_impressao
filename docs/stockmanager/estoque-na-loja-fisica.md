# Estoque e contas na loja física

Este guia reúne o que o Sebrae, os sistemas de gestão e os contadores recomendam para o estoque e as contas de uma loja pequena com
balcão, e mostra como fazer cada coisa no StockManager. As fontes estão no fim.

A ideia central é simples: **ter o produto que vende, na hora em que o cliente procura, sem dinheiro parado em mercadoria que não
sai e sem pagar conta atrasada**. Tudo abaixo serve a isso.

- [1. Cadastro: o mínimo, bem feito](#1-cadastro-o-mínimo-bem-feito)
- [2. Chegada da mercadoria: conferir antes de dar entrada](#2-chegada-da-mercadoria-conferir-antes-de-dar-entrada)
- [3. Custo: o de cada compra e o custo médio](#3-custo-o-de-cada-compra-e-o-custo-médio)
- [4. Quando pedir: estoque mínimo e ponto de pedido](#4-quando-pedir-estoque-mínimo-e-ponto-de-pedido)
- [5. Giro e cobertura: o que vende e o que está parado](#5-giro-e-cobertura-o-que-vende-e-o-que-está-parado)
- [6. Curva ABC: onde pôr a atenção](#6-curva-abc-onde-pôr-a-atenção)
- [7. Contagem: inventário geral e rotativo](#7-contagem-inventário-geral-e-rotativo)
- [8. Perdas, avarias e trocas](#8-perdas-avarias-e-trocas)
- [9. Fornecedores e contas a pagar](#9-fornecedores-e-contas-a-pagar)
- [10. Rotina sugerida](#10-rotina-sugerida)
- [Fontes](#fontes)

## 1. Cadastro: o mínimo, bem feito

Cada tamanho e cor é um item de estoque. Numa loja de roupa ou calçado, "Tênis de corrida" não basta: o cliente procura o 38 preto, e é
esse saldo que precisa estar certo. Código de barras em tudo evita digitar errado no caixa e na contagem.

**No StockManager.** Em **Tamanhos, cores e foto…**, a grade gera uma variação para cada combinação, com código, código de barras e
saldo próprios. Só o nome e o preço são obrigatórios; fornecedor, custo e estoque mínimo podem ser preenchidos depois, mas valem a
pena: são eles que alimentam os passos abaixo. O fornecedor digitado no produto entra sozinho no cadastro de **Fornecedores**.

## 2. Chegada da mercadoria: conferir antes de dar entrada

O Sebrae recomenda conferir a nota fiscal com o pedido e com as peças (quantidade, tamanho, cor e preço) **antes** de dar entrada. A
diferença descoberta depois vira discussão com o fornecedor, e o estoque do sistema fica errado até alguém perceber.

**No StockManager.**

1. **Entrada de estoque**, tipo **Compra ou reposição**: informe a quantidade, o **Fornecedor** (vem do produto), o **Custo de cada
   peça** como está na nota e o **Nº da nota fiscal**. A janela mostra o total da entrada para conferir com a nota.
2. Em **A Pagar**, lance a nota com as parcelas combinadas (por exemplo, 3 vezes, a cada 30 dias). Assim a compra já entra na conta do
   que a loja deve.
3. A ficha do fornecedor mostra o que chegou dele, quando e por quanto; a planilha **Compras** traz cada entrada com a nota e o custo.

## 3. Custo: o de cada compra e o custo médio

O mesmo produto costuma chegar por preços diferentes ao longo do ano. O jeito recomendado de saber quanto custa o que está na
prateleira é o **custo médio ponderado**, recalculado a cada compra:

> custo médio = (saldo × custo atual + quantidade comprada × custo da compra) ÷ (saldo + quantidade comprada)

Exemplo: há 10 pares a R$ 80,00 e chegam 20 a R$ 95,00. O custo médio fica (10 × 80 + 20 × 95) ÷ 30 = **R$ 90,00**.

Frete e ICMS-ST pago na compra podem entrar no custo; essa regra depende do regime de tributação da loja, então confirme com o
contador.

**No StockManager.** O custo de cada compra fica guardado na própria entrada e aparece em **Entradas e saídas**, na ficha do
fornecedor e na planilha **Compras**. O campo **Compra (R$)** do produto é o custo usado nas margens e nos relatórios: ao receber
mercadoria por outro preço, atualize-o com o custo médio da conta acima. A planilha **Compras** já traz as quantidades e os custos para
fazer essa conta no Excel. Custos e margens só aparecem para quem tem a permissão de ver custos.

## 4. Quando pedir: estoque mínimo e ponto de pedido

Faltar o que vende é venda perdida; sobrar o que não vende é dinheiro parado. Duas medidas resolvem a maior parte:

- **Estoque mínimo (ou de segurança)**: a quantidade que cobre atrasos do fornecedor e semanas de venda acima do normal;
- **Ponto de pedido**: o saldo em que é hora de pedir de novo, para a mercadoria chegar antes de acabar:

> ponto de pedido = venda média por dia × prazo de entrega do fornecedor + estoque de segurança

Exemplo: a loja vende 2 pares por dia, o fornecedor entrega em 15 dias e a segurança é de 6 pares. O pedido sai quando restarem
2 × 15 + 6 = **36 pares**.

**No StockManager.**

- **Estoque mínimo** no cadastro do produto. O **Início** avisa quantos itens estão abaixo dele, e **Consultas > Estoque atual** filtra
  "abaixo do mínimo"; o relatório **Abaixo do mínimo** imprime a lista para o pedido;
- **Prazo de entrega** no cadastro do fornecedor;
- a venda média sai do relatório **Vendas por produto** de um período (por exemplo, os últimos 90 dias divididos por 90).

Use o ponto de pedido como estoque mínimo dos produtos que vendem sempre. Nos de coleção, que não serão repostos, o mínimo pode ficar
em branco.

## 5. Giro e cobertura: o que vende e o que está parado

- **Giro**: quantas vezes o estoque "se renova" num período (vendido ÷ estoque médio). Giro alto é dinheiro voltando rápido;
- **Cobertura**: por quantos dias o saldo dura no ritmo atual (saldo ÷ venda média por dia). Com 200 pares e venda de 10 por dia, a
  cobertura é de 20 dias.

Na moda, a coleção perde valor no fim da estação. Mercadoria com cobertura muito longa deve ir para promoção enquanto ainda vende, em
vez de ser guardada para o ano seguinte.

**No StockManager.** Os relatórios **Produtos parados**, **Mais vendidos** e **Menos vendidos** mostram o que gira e o que não gira,
e **Posição de estoque** mostra o saldo e o valor parado. O **preço promocional** do produto, com início e fim, vale sozinho no caixa
durante a promoção, e as etiquetas saem com ele quando se marca **Usar o preço promocional**.

## 6. Curva ABC: onde pôr a atenção

Em quase toda loja, poucos produtos fazem a maior parte do faturamento. A curva ABC separa:

- **A**: os que somam cerca de 80% das vendas. Não podem faltar: confira o saldo toda semana;
- **B**: os próximos 15%;
- **C**: os 5% restantes, geralmente a maioria dos itens. São os candidatos a sair do mix, principalmente os com cobertura acima de
  seis meses.

**No StockManager.** Exporte o relatório **Vendas por produto** do período, ordene pelo valor vendido e acumule as porcentagens no
Excel: até 80%, curva A; até 95%, B; o resto, C.

## 7. Contagem: inventário geral e rotativo

O saldo do sistema só vale se bater com a prateleira. Erros de digitação, trocas lançadas de qualquer jeito e furtos fazem os dois se
afastarem. O recomendado é combinar:

- **Inventário geral**, uma ou duas vezes por ano, com a loja fechada, por exemplo no fim de cada estação;
- **Contagem rotativa**: um grupo por semana (um corredor, uma marca, uma categoria), e os itens da curva A todo mês.

**No StockManager.** Exporte **Estoque atual** como folha de contagem. Quando o número não bater, use **Ajuste** (em **Mais ações**):
você informa quanto há, e o programa registra a diferença, com quem fez e quando, em **Entradas e saídas**. Nenhuma movimentação é
apagada.

## 8. Perdas, avarias e trocas

Toda saída que não é venda precisa ser lançada com o tipo certo, para o saldo continuar certo e para a loja enxergar quanto perde.

**No StockManager.** A **Saída de estoque** tem os tipos **Perda**, **Avaria** e **Uso, brinde ou transferência**; o motivo é
opcional. Na devolução de um cliente, a peça marcada como avariada volta e sai em seguida como avaria, para não ser vendida de novo.

## 9. Fornecedores e contas a pagar

As recomendações para pagar fornecedores sem aperto se repetem em todas as fontes:

- **Toda conta lançada**, com fornecedor, valor e vencimento, assim que a nota ou o boleto chega. Conta que fica só na gaveta é conta
  esquecida;
- **Olhar a semana antes de ela começar**: o que vence nos próximos dias e se o caixa e o que há para receber cobrem;
- **Prazo de pagamento maior que o de recebimento**: negociar 30/60/90 dias com os fornecedores e prazos curtos com os clientes;
- **Evitar atraso**, que custa multa e juros e estraga a relação com o fornecedor, e **pagamento em dobro**, que acontece quando não
  há registro do que já foi pago;
- **Contas a pagar separadas das contas a receber**, e as duas conferidas com o extrato do banco;
- **Planejar as compras grandes** (volta às aulas, Dia das Mães, Black Friday e Natal) junto com as parcelas que elas criam.

**No StockManager.**

| Recomendação | Onde |
| --- | --- |
| Lançar todas as contas, das notas às despesas fixas | **A Pagar > Nova conta**, com parcelas divididas ou repetidas (aluguel do ano em 12 contas) |
| Ver o que vence | O **Início** avisa as contas vencidas e as que vencem em 7 dias; **A Pagar** filtra por vencimento: hoje, próximos 7 ou 30 dias, este mês, o próximo |
| Condições do fornecedor | **Condições de pagamento** no cadastro, mostradas ao lançar a conta |
| Pagar no todo ou em parte | **Pagar**: um valor menor quita primeiro as que vencem antes |
| Não pagar duas vezes | Cada pagamento fica registrado com o dia, a forma e quem lançou; o mesmo pagamento enviado duas vezes não é gravado em dobro |
| Dinheiro da gaveta | **O dinheiro saiu da gaveta do caixa** lança a despesa no caixa aberto, e a conferência da gaveta continua certa |
| Conferir com o banco | **Exportar pagamentos**, em **A Pagar**, e a planilha **Recebimentos** do mesmo período, em **Ajustes > Importar e exportar** |
| Entregar ao contador | Planilhas de contas a pagar, contas pagas, compras, recebimentos e caixas, por período, em **Ajustes > Importar e exportar** |

## 10. Rotina sugerida

| Quando | O que fazer |
| --- | --- |
| Todo dia | Abrir o caixa com o troco e fechá-lo contando a gaveta. Olhar no **Início** as contas e as parcelas que vencem |
| Quando chega mercadoria | Conferir a nota com o pedido e as peças; dar **Entrada** com fornecedor, custo e nota; lançar a nota em **A Pagar** |
| Toda semana | Ver o que está **abaixo do mínimo** e fazer os pedidos, contando o prazo de entrega. Contar um grupo de produtos. Cobrar as parcelas vencidas |
| Todo mês | Conferir os pagamentos e os recebimentos com o extrato. Ver **Mais vendidos** e **Produtos parados**. Fazer uma cópia de segurança em pen drive |
| Fim de estação | Pôr em promoção o que está parado. Fazer o inventário geral com a loja fechada |
| Antes das datas fortes | Planejar as compras pelo que vendeu no ano anterior e pelas parcelas que já estão em aberto |

## Fontes

Estoque:

- Sebrae Pernambuco, [Guia completo de gestão de estoque para o varejo de moda](https://sebrae.com.br/Sebrae/Portal%20Sebrae/UFs/PE/Anexos/Guia%20completo%20de%20gest%c3%a3o%20de%20estoque%20para%20o%20varejo%20de%20moda.pdf)
- Sebrae RS, [Como montar o estoque de uma loja de roupas](https://conhecimento.sebraers.com.br/wp-content/uploads/2023/07/COmo-montar-estoque-loja-de-ropas-JUNHO23-11893.pdf)
- Sebrae RS, [Venda mais com menos estoque](https://conhecimento.sebraers.com.br/wp-content/uploads/2023/07/E-book-Venda-mais-com-menos-estoque-13213.pdf)
- Sebrae PR, [Estoque é o pulmão do comércio](https://sebraepr.com.br/comunidade/artigo/estoque-e-o-pulmao-do-comercio-quando-o-excesso-ou-a-falta-comprometem-o-folego-financeiro)
- Sebrae RJ, [Mix de produtos](https://sebrae.com.br/Sebrae/Portal%20Sebrae/UFs/RJ/Anexos/Mix%20de%20produtos.pdf)
- Mercado Pago, [Controle de estoque para pequenos varejos](https://www.mercadopago.com.br/blog/controle-estoque-pequenos-varejos-dia-das-maes)
- Central do Varejo, [gestão de estoque no varejo](https://centraldovarejo.com.br/?p=40967)
- Shopify, [Gestão de estoque](https://www.shopify.com/br/blog/gestao-de-estoque)
- DHL, [Giro de estoque](https://www.dhl.com/discover/pt-br/conselhos-de-comercio-eletronico/giro-de-estoque)
- Nuvemshop, [Giro de estoque](https://www.nuvemshop.com.br/blog/giro-de-estoque/)
- Omie, [Cobertura de estoque: o que é e como calcular](https://www.omie.com.br/blog/cobertura-de-estoque-o-que-e-e-como-calcular/)
- TOTVS, [Cobertura de estoque](https://www.totvs.com/blog/gestao-varejista/cobertura-de-estoque/)

Custo:

- Omie, [Custo médio ponderado](https://www.omie.com.br/blog/custo-medio-ponderado-como-funciona-essa-administracao-de-estoques/)
- Tray, [Custo médio](https://www.tray.com.br/escola/custo-medio/)
- Suno, [Custo médio ponderado](https://www.suno.com.br/artigos/custo-medio-ponderado)
- Fórum Contábeis, [Cálculo do custo na entrada de notas fiscais](https://www.contabeis.com.br/forum/tributos-estaduais-municipais/312379/calculo-do-custo-para-entrada-de-notas-fiscais/)

Contas a pagar:

- Conta Azul, [Pagamento de fornecedores](https://contaazul.com/blog/pagamento-de-fornecedores/) e
  [Controle de contas a pagar](https://contaazul.com/blog/controle-de-contas-a-pagar/)
- Bling, [Como organizar as contas a pagar](https://blog.bling.com.br/organizar-contas-a-pagar/)
- Tray, [Contas a pagar e a receber](https://www.tray.com.br/escola/contas-a-pagar-e-a-receber/)
- Mercado Pago, [Fluxo de caixa, contas a pagar e a receber](https://www.mercadopago.com.br/blog/fluxo-de-caixa-contas-pagar-receber-negocio)
- Serasa Experian, [Gestão financeira para pequenas empresas](https://www.serasaexperian.com.br/conteudos/gestao-financeira-para-pequenas-empresas/)
