# Reorganização do StockManager no formato do sistema atual da loja

A loja usa hoje um sistema em planilha com uma barra de módulos no alto: Produtos, Vendas, Clientes, Fornecedores, A Receber, A Pagar,
Consultas, Caixa, Canc. Venda, Gráficos, Orçamento, E-mail, Etiquetas e Ajustes. Cada módulo tem a pesquisa no alto, a lista no meio e o
formulário embaixo, com os botões Novo, Cadastrar, Alterar, Excluir e Exportar.

O StockManager passa a seguir essa organização, para que quem já usa o sistema atual encontre tudo no mesmo lugar. A aparência fica mais
simples: branco, cinza e um único azul, com ícones de uma cor só.

## Como cada módulo fica

| Módulo do sistema atual | No StockManager | Etapa |
| --- | --- | --- |
| Produtos | Lista e formulário na mesma tela, com os campos da planilha: código de barras, nome, unidade, marca, fornecedor, valor de compra, % de lucro, varejo e atacado, quantidade para atacado, estoque mínimo e outras informações. Novo, Cadastrar, Alterar, Excluir e "Não limpar campos". A entrada de mercadoria (quantidade e número da nota fiscal) é feita no próprio formulário, com a conta "estoque atual + compras = estoque final". Tamanhos, cores, foto e promoção ficam no cadastro completo, e as categorias são opcionais. | 8, concluída |
| Vendas | Abas Nova venda e Vendas realizadas. Nova venda é a tela de caixa: pesquisa ou leitor de código de barras, quantidade × valor (varejo ou atacado), lista da venda com quantidade e subtotal, cliente e o botão Finalizar, que pede a forma de pagamento, calcula o troco e imprime o comprovante. Em Vendas realizadas ficam a devolução, o cancelamento e a segunda via do comprovante. | 8, concluída |
| Etiquetas | Lista de produtos e quantidades montada no StockManager e impressa pelo LabelStudio, com os modelos e as impressoras de lá. Opções para tirar o preço de varejo ou o de atacado e para usar o promocional. | 8, concluída |
| Início | Resumo do dia, com o botão Nova venda. | 8, concluída |
| Consultas | Abas: estoque atual, entradas e saídas (com o número da nota fiscal) e relatórios. | 8, concluída |
| Ajustes | Abas: configurações da loja, usuários e acessos, cópias de segurança e importação de planilhas. A planilha de estoque do sistema atual já é reconhecida pela importação de produtos. | 8, concluída |
| Clientes | Lista e formulário na mesma tela, com o histórico de compras. | 9 |
| Fornecedores | Cadastro com contato, condições de pagamento e prazo de entrega, ligado ao campo Fornecedor dos produtos, às entradas de mercadoria (com a nota e o custo) e às contas a pagar. Ficha com os produtos, as compras e as contas do período. | 10, concluída |
| A Receber | Parcelas do carnê no nome do cliente, fiado, boleto e cheque, com vencimento, baixa total ou parcial (por parcela ou por saldo), estorno com motivo, comprovante e impressão do carnê. | 9, concluída |
| Canc. Venda | Pesquisa da venda ou do item e cancelamento total ou parcial, com o motivo e a autorização. | 9 |
| Caixa | Abertura com troco, reforço, sangria, despesa, fechamento com a conferência do dinheiro e resumo por forma de pagamento. Opção de só vender com o caixa aberto. | 10, concluída |
| A Pagar | Notas dos fornecedores e despesas da loja, em parcelas divididas ou repetidas, com pagamento total ou parcial, saída pela gaveta do caixa, estorno com motivo e cancelamento. Filtros por situação, fornecedor, categoria e período do vencimento, do pagamento ou do lançamento. | 10, concluída |
| Orçamento | Orçamento com validade, desconto, impressão e conversão em venda. | 11 |
| Gráficos | Vendas por dia e por mês, por forma de pagamento e os produtos mais vendidos. | 11 |
| Dados do sistema atual | Importação das planilhas exportadas pelo sistema atual: produtos, clientes e contas a receber. | 12 |

## O que fica de fora, e por quê

- **Sexo e RG dos clientes.** A loja não precisa deles para vender, e a LGPD pede guardar só o necessário.
- **Consulta do CEP nos Correios e envio de e-mail.** Dependem de internet e, no caso do e-mail, de guardar a senha de uma conta. Podem ser
  acrescentados depois, se a loja quiser.
- **Data de fabricação e de validade.** Servem a alimentos e remédios, não a roupas.
- **Importar o XML da nota fiscal eletrônica.** A entrada de mercadoria é digitada, com o número da nota. Ler o XML pede tratar os
  códigos e as unidades de cada fornecedor e pode vir depois.
- **Etiquetas em PDF ou Excel pelo StockManager.** A impressão é do LabelStudio, que já sai em PDF pela impressora "Microsoft Print
  to PDF". Duplicar esse caminho no StockManager iria contra a regra de não ter dois mecanismos de impressão.
- **Kit de produtos, comissão de vendedores e programa de fidelidade.** Ficam para depois das etapas acima.
- **Pagamentos.** Como antes, o StockManager só registra como o cliente pagou. Não gera PIX, boleto nem cobrança e não passa cartão.
