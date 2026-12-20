# StockManager: especificação

Versão revisada do pedido original. Substitui as suposições por fatos do repositório, resolve as contradições e dá a cada regra
um comportamento que pode ser testado. O porquê de cada mudança está em [analise-e-plano.md](analise-e-plano.md).

## 1. Papel e objetivo

Atue como arquiteto e desenvolvedor sênior em C#, .NET 10 e WPF. Construa o **StockManager**, aplicativo de Windows para produtos,
estoque, clientes e registro de vendas de uma loja de roupas, **no mesmo repositório e na mesma solução do LabelStudio**, que já
existe, está em uso (versão 1.0.0) e imprime etiquetas em uma Elgin L42 Pro Full.

Prioridades, nesta ordem, quando houver conflito: não quebrar o LabelStudio; um só cadastro de produtos; não perder nem alterar
dados em silêncio; estoque correto; vendas bem registradas; cópia de segurança; importação e exportação; interface simples.

## 2. Limites

1. Não criar outro repositório, outro banco nem outro cadastro de produtos.
2. Não copiar o mecanismo de impressão, os modelos de etiqueta nem os controles visuais do LabelStudio: compartilhar.
3. Não integrar com bancos, adquirentes, maquininhas ou gateways; não gerar PIX, QR Code de cobrança ou boleto; não processar cartões.
4. Nunca guardar número completo de cartão, código de segurança ou credenciais financeiras.
5. Não gerar EAN/GTIN próprio. Códigos internos usam CODE 128.
6. Nenhum botão sem função, tela demonstrativa ou método vazio. O que não for entregue não aparece na tela.

## 3. Base existente a reaproveitar

| Necessidade | Já existe em |
| --- | --- |
| Entidades e regras comuns | `LabelStudio.Domain`, `LabelStudio.Application` |
| SQLite, migrações, cópia e restauração, registro em arquivo | `LabelStudio.Infrastructure` |
| Códigos de barras e dígito verificador GS1 | `LabelStudio.Barcode` |
| Impressão, modelos de etiqueta, visualização | LabelStudio |
| Tema, estilos, controles, diálogos, avisos, janela principal | `LabelStudio.Desktop` (extrair para uma biblioteca comum) |

Siga as convenções do código: identificadores em inglês; comentários, textos e nomes de testes em português; dinheiro em centavos
inteiros; datas em UTC, exibidas no horário local; pesquisa sem acentos; regras fora das telas.

## 4. Dados compartilhados

1. Um único arquivo SQLite, na pasta de dados que o LabelStudio já usa (`%LOCALAPPDATA%\LabelStudio` ou a escolhida pelo usuário).
2. Um único `DbContext` e uma única sequência de migrações. Os dois aplicativos trazem o mesmo conjunto.
3. Só um processo por vez prepara o banco (restaurar, atualizar). Atualização e restauração exigem que o outro aplicativo esteja
   fechado; se não estiver, a mensagem diz qual fechar e nada é alterado.
4. Toda atualização de esquema é precedida de cópia automática. Dados de versão mais nova são recusados sem alteração.
5. Modo WAL sempre ativo, inclusive depois de restaurar. Escritas em transação imediata, com espera limitada e mensagem clara.
6. Gravar uma parte dos dados não pode desfazer o que o outro aplicativo gravou: preferências são salvas por chave, produtos têm
   controle de versão e o saldo só muda por movimentação.
7. Pastas de rede são recusadas.

**Atualização a partir da versão 1.0.0.** Os produtos existentes são preservados com os mesmos códigos. Códigos vazios continuam
vazios e códigos repetidos continuam como estão, sinalizados para correção; a exclusividade vale para o que for gravado a partir de então.

## 5. Produtos

**Produto e variação.** Um *produto* reúne os dados comuns; cada *variação* (tamanho e cor) é o que se vende, se estoca e se
etiqueta. Produto sem grade tem uma única variação, sem tamanho nem cor. O LabelStudio enxerga as variações.

Dados comuns: nome, descrição, categoria ou subcategoria (opcional), marca, fabricante, fornecedor principal, unidade de medida,
custo, preço de venda (varejo), preço de atacado com a quantidade a partir da qual ele vale, preço promocional com início e fim,
estoque mínimo e máximo, localização, peso, dimensões, foto, observações internas, situação.

Dados da variação: identificador (GUID), código exclusivo, código de barras exclusivo, tamanho, cor, saldo, situação e, quando
diferentes do produto, preço (e promocional), custo e estoque mínimo.

1. Código automático `PRD-000001`, de uma sequência que nunca volta; variações recebem `PRD-000001-01`. O usuário pode digitar outro.
2. Código de barras interno automático: 10 números, tamanho que nenhum GTIN tem, em CODE 128. Códigos com 8, 12, 13 ou 14 números
   são tratados como GTIN e precisam ter o dígito verificador correto.
3. Não pode haver dois produtos com o mesmo código, nem duas variações com o mesmo código de barras.
4. O que é alterado no produto vale para as variações que não têm valor próprio.
5. Grade criada de uma vez: informados os tamanhos e as cores, o sistema gera as combinações que faltam.
6. Lucro por unidade = venda − custo. Margem = lucro ÷ venda. A tela mostra a fórmula. No formulário de Produtos, a **% de lucro** é
   calculada sobre o custo (lucro ÷ custo), como na planilha da loja: digitar a porcentagem calcula o varejo, e digitar o varejo
   mostra a porcentagem.
7. Excluir só é possível sem movimentações nem vendas. Havendo histórico, o produto é desativado. Vale também no LabelStudio.
8. Unidades como metro e quilo aceitam até três casas decimais; peça, par e caixa só aceitam inteiros.
9. **Atacado.** O preço de atacado é opcional e vale para todas as variações. Ele vale para o item da venda quando o operador o
   escolhe ou quando a quantidade do item chega à "quantidade para atacado"; com a quantidade zerada, só quando o operador escolhe.
   Se o preço do dia, em promoção, for menor, vale o menor.

**Categorias** são opcionais: a configuração "Organizar os produtos em categorias" mostra ou esconde a aba, o filtro, a coluna e o
campo. Desligada, as categorias já criadas continuam guardadas e voltam ao religar. Elas têm um nível de subcategoria e nome exclusivo
dentro do mesmo nível. Categoria com produtos não é excluída sem que o usuário escolha para onde eles vão.

**Tela de Produtos.** Segue o sistema em planilha que a loja usava: pesquisa e filtros (marca, fornecedor, categoria, situação e
estoque) no alto, a lista no meio e o formulário embaixo, com **Novo**, **Cadastrar**, **Alterar** e **Excluir**.

1. O formulário tem os campos da planilha da loja: código de barras, nome, unidade, marca, fornecedor, compra, % de lucro, varejo,
   atacado, quantidade para atacado, estoque mínimo e outras informações. Marca e fornecedor sugerem os nomes já usados.
2. O quadro do estoque mostra "estoque atual + compras = estoque final", com o número da nota fiscal. No produto novo, a quantidade
   é o estoque inicial; no cadastrado, vira uma entrada de estoque, e **Retirar** a transforma em saída. Produtos com grade mostram o
   saldo somado, e a entrada é feita em cada variação.
3. **Não limpar campos** mantém o formulário preenchido depois de cadastrar, menos o código de barras.
4. Nada é sobrescrito em silêncio: o formulário avisa quando há alterações sem gravar e quando o produto mudou em outra janela ou no
   LabelStudio, e nesse caso a gravação é recusada.
5. Grade, foto, promoção, categoria e os demais dados ficam no cadastro completo, aberto por "Tamanhos, cores e foto…".
6. Quem não pode ver custos não vê a coluna de compra nem os campos de compra e de lucro.

## 6. Estoque

1. O saldo só muda por movimentação, e as duas gravações acontecem na mesma transação.
2. Movimentações não são alteradas nem apagadas; erros são corrigidos por ajuste. O próprio banco impede.
3. Tipos: estoque inicial, importação, entrada, devolução, cancelamento de venda, ajuste (informa-se a quantidade contada), venda,
   saída, perda e avaria.
4. Cada movimentação guarda produto, quantidade, saldo resultante, data e hora, motivo, origem, venda relacionada, observações e
   quem a fez: o usuário que entrou e, quando foi outra pessoa, quem autorizou ("Davi, autorizado por Carla"). Antes do primeiro
   usuário, vale o nome do usuário do Windows.
5. Saldo negativo é impedido, salvo se a configuração "permitir venda sem estoque" estiver ligada (vale só para vendas).
6. *Sem estoque*: saldo menor ou igual a zero. *Estoque baixo*: acima de zero e até o mínimo, quando o mínimo é maior que zero.
7. Entradas e o estoque inicial aceitam o número da nota fiscal da compra, que aparece em "Entradas e saídas" e na exportação das
   movimentações. A nota não é lida nem importada: a entrada é digitada.

## 7. Clientes

Nome ou razão social (único campo obrigatório), pessoa física ou jurídica, CPF/CNPJ, telefone, WhatsApp, e-mail, nascimento,
endereço e observações.

1. CPF e CNPJ validados pelo dígito verificador e exclusivos. CNPJ aceita também o formato com letras, em vigor desde julho de 2026.
2. A ficha mostra, em uma tela só, os dados e o histórico: compras, itens, valores, descontos, modalidades, devoluções e cancelamentos.
3. Cliente sem vendas pode ser excluído. Com vendas, pode ser anonimizado: os dados pessoais são apagados e as vendas permanecem,
   em nome de "Cliente removido".
4. Um cliente novo pode ser cadastrado sem sair da venda.

## 8. Vendas

Registro de uma venda já negociada e paga por fora, numa tela de caixa: leitor ou pesquisa, quantidade, a lista da venda com o
total e o botão Finalizar, que abre a forma de pagamento.

1. Itens por pesquisa ou leitor de código de barras; cliente opcional ("Consumidor não identificado").
2. Número sequencial exclusivo. Confirmar duas vezes a mesma venda grava uma só.
3. Registrar a venda e baixar o estoque é uma operação única: ou tudo é gravado, ou nada.
4. Produto inativo ou sem saldo não é vendido.
5. Nome, código, tamanho, cor, preço e custo ficam gravados como estavam no momento da venda.
6. Vendas concluídas não são editadas nem excluídas: são canceladas (com justificativa) ou devolvidas, no todo ou em parte.

**Pagamento.** Modalidades: PIX, dinheiro, cartão de crédito, cartão de débito, boleto, transferência, depósito e outro. Uma venda
pode ter várias; a soma tem de ser igual ao total. Em cada uma o operador informa **quanto já foi recebido**. A situação decorre
disso: *pago*, *pendente* ou *parcialmente pago*; *cancelado* quando a venda é cancelada. A tela avisa que é uma informação do operador.
Complementos: parcelas no crédito; vencimento e identificador no boleto; identificador no PIX. No dinheiro, o operador pode digitar
o valor entregue: o troco é mostrado, anotado na venda e impresso no comprovante, mas não entra no valor recebido.

**Desconto.** Preço promocional dentro da validade entra sozinho e não conta como desconto do operador. Descontos do operador, por
item ou no total, em valor ou percentual, respeitam o limite configurado, conferido por item e na venda toda. Acima dele, só com a
permissão "Conceder descontos acima do limite", de quem está vendendo ou de quem autorizar na hora com o próprio usuário e senha; a venda
guarda o nome de quem autorizou. Sem usuários cadastrados ninguém pode autorizar, e o limite vale para todos. O desconto no total é
rateado entre os itens em centavos, sem sobra nem falta.

**Devolução.** Por item e quantidade, com motivo. Gera entrada no estoque; peça avariada gera a entrada e, em seguida, a baixa por
avaria. O valor devolvido usa o preço efetivamente pago. **Cancelamento** devolve ao estoque o que ainda não tinha voltado.

Vendas pendentes não contam como recebidas; canceladas não contam como vendidas; devoluções reduzem o valor vendido.

**Comprovante.** Ao concluir a venda, e depois em "Vendas realizadas", o comprovante pode ser impresso pela janela de impressão do
Windows, em bobina de 80 ou 58 mm ou em folha A4, conforme Ajustes. Traz os dados da loja, itens, totais, como o cliente pagou, troco,
o que ficou para receber, devoluções, cancelamento e a mensagem da loja, e diz "Documento sem valor fiscal". A venda é relida antes
de imprimir, para que devoluções e cancelamentos apareçam.

## 9. Etiquetas

1. O módulo Etiquetas monta a lista: leitor ou pesquisa, quantidade por variação (até 2.000 por linha), "Uma de cada" e "Igual ao
   estoque". Em Produtos e em Estoque atual, o botão Etiquetas traz os marcados. A lista enviada pode ser recuperada.
2. Opções: usar o preço promocional, sem o preço de varejo e sem o preço de atacado. O padrão é o preço de venda, porque a etiqueta
   continua na peça depois da promoção.
3. O pedido leva identificadores, quantidades e as opções. O LabelStudio consulta o cadastro, preenche os campos e o usuário
   escolhe o modelo, confere a visualização e imprime pelo mecanismo existente.
4. Funciona com o LabelStudio aberto ou fechado. Pedido não atendido em 15 minutos perde a validade.
5. A etiqueta ganha os campos **Marca** e **Preço de atacado**, que os modelos existentes não usam até serem incluídos.
6. O StockManager não gera PDF nem planilha de etiquetas: a impressão, inclusive em PDF pela impressora "Microsoft Print to PDF", é
   do LabelStudio.

## 10. Importar (Excel e CSV) e exportar (Excel)

Exporta produtos com variações, categorias, clientes, fornecedores, estoque, movimentações, compras, vendas, itens, pagamentos,
contas a receber, recebimentos, contas a pagar, contas pagas, caixas, lançamentos do caixa e relatórios em pastas de trabalho do Excel
(`.xlsx`), que também abrem no LibreOffice e no Google Planilhas. Cada lista tem o seu botão Exportar, que grava o que ela mostra com a
pesquisa e os filtros da tela.

Importa produtos com variações, categorias, clientes e estoque inicial, inclusive a planilha de estoque do sistema antigo da loja,
cujas colunas são reconhecidas pelo nome (as de totais e de situação ficam de fora, porque são calculadas): escolher arquivo, associar colunas, ver erros por linha e a
prévia, escolher o que fazer com registros existentes (só novos, só atualizar, ou ambos) e confirmar. Lê pastas de trabalho do Excel
(`.xlsx` e `.xlsm`) e CSV em UTF-8 ou Windows-1252, com `;`, `,` ou tabulação, valores e datas brasileiros. Nada é gravado antes da
confirmação; a gravação é uma transação. Quantidades importadas viram movimentações. Modelos prontos para baixar, em `.xlsx`.

Decisões da implementação:

1. **Exportação.** Cadastros e estoque saem completos; movimentações, compras, vendas, itens vendidos, pagamentos, contas, recebimentos
   e caixas, do período escolhido. Contas a pagar e contas pagas pedem também "Lançar, pagar e cancelar contas a pagar", e caixas e
   lançamentos, "Abrir e fechar o caixa"; o que se deve a cada fornecedor só sai na planilha de fornecedores para quem cuida das contas.
   Produtos, categorias e clientes saem com os mesmos cabeçalhos da importação, para voltar a ser importados; a coluna
   "Identificador" reconhece a variação mesmo que o código mude. Custos só saem para quem pode vê-los. Uma aba com o nome da
   planilha e o cabeçalho fixo; valores em reais saem como números com duas casas, quantidades como números e datas como datas, para
   somar e filtrar no Excel. Códigos com zero à esquerda ou com mais de 11 algarismos, como os de barras, ficam como texto, e nenhum
   texto vira fórmula, mesmo começando com `=`. Lida de volta, a planilha devolve os valores como o Excel os mostra, e por isso a
   exportação de produtos volta pela importação sem mudar nada.
2. **Leitura.** O formato vem do conteúdo, não da extensão. No Excel, sem precisar dele instalado: a aba e a linha do cabeçalho são as
   que têm mais colunas reconhecidas, entre as dez primeiras linhas preenchidas de cada aba, o que pula títulos em cima da tabela; as
   abas visíveis vêm antes das escondidas. Os valores chegam como se tivessem sido digitados: números com vírgula decimal e até 15
   algarismos, datas `dd/mm/aaaa`, verdadeiro e falso como Sim e Não, fórmulas pelo último resultado gravado e códigos em formato
   `0000000000000` com os zeros à esquerda. Arquivos `.xls`, `.xlsb`, `.ods` e pastas protegidas por senha são recusados com a orientação
   de salvar como `.xlsx`. No CSV, UTF-8 com ou sem marca, UTF-16 e Windows-1252, e o separador vem da primeira linha ou de uma linha
   `sep=`. Limite de 50.000 linhas e 30 MB. O modelo baixado é uma pasta de trabalho com o cabeçalho fixo e as colunas de códigos,
   documentos e telefones formatadas como texto.
3. **Colunas.** Reconhecidas pelo nome e por sinônimos comuns, sem diferença de acentos e maiúsculas, e ajustáveis antes da prévia.
   Uma coluna alimenta um campo só, e é preciso associar ao menos uma que identifique o registro.
4. **Reconhecimento.** Produtos pelo identificador, código da variação, código de barras ou código do produto; pelo nome só quando a
   linha não traz código nenhum, e, se houver dois produtos com aquele nome, a linha pede um código. Clientes pelo CPF ou CNPJ e, sem
   eles, pelo nome, com a mesma regra. Categorias pelo nome e pela principal.
5. **Nada se perde sem aviso.** Células em branco mantêm o que está cadastrado: a importação nunca apaga um valor. A prévia lista,
   campo a campo, o que muda em cada linha.
6. **Estoque.** Só as variações novas recebem estoque inicial, lançado como movimentação "Importação". O saldo das cadastradas não
   muda; quando a planilha traz outro saldo, a prévia avisa que a correção é um ajuste em Estoque.
7. **Produto sem grade.** Sem tamanho nem cor, o produto tem um código só: "Código do produto" vale como o da variação, e os dois
   preenchidos e diferentes são um erro.
8. **Vícios do Excel.** Códigos em notação científica, como `7,89E+12`, são erro, porque algarismos se perderam. CPF, CNPJ e CEP sem
   os zeros à esquerda são completados, com aviso, quando o resultado é válido.
9. **Tudo ou nada.** Qualquer linha com erro impede a importação. A gravação é uma transação única, com as mesmas conferências da
   gravação de cada cadastro: versão do produto, códigos exclusivos, CPF e CNPJ sem repetição. Ao confirmar, a prévia é refeita e
   comparada com a que a pessoa viu; se os dados mudaram nesse meio-tempo, aqui ou no LabelStudio, nada é gravado e a prévia nova é
   mostrada para conferir de novo.
10. **Permissões.** Importar e exportar pede "Importar e exportar planilhas"; importar produtos e categorias pede também "Cadastrar e
    alterar produtos, preços e categorias", e importar clientes, "Cadastrar e alterar clientes". Quem não tem pode pedir a
    autorização de quem tenha.

## 11. Cópia de segurança

1. Manual e automática (diária ou semanal), em pasta escolhida, com limite de cópias automáticas guardadas. A automática roda com o
   StockManager aberto; se passou da hora com ele fechado, roda na abertura seguinte.
2. Um arquivo contém tudo: dados, fotos, logotipo, modelos e configurações. Cada cópia é conferida depois de gravada.
3. Restaurar: conferir arquivo e versão, confirmar, guardar a situação atual, trocar, conferir de novo. O LabelStudio precisa estar fechado.

Decisões da implementação:

1. **Agenda.** Diária é a primeira cópia de cada dia, no horário local; semanal, sete dias depois da última; também pode ser
   desligada. O padrão é diária, guardando as 15 mais recentes (de 1 a 365). A cópia automática é feita um minuto depois de o
   StockManager abrir, para não disputar o disco com a primeira tela, e na hora marcada enquanto ele estiver aberto.
2. **Falhas.** Uma cópia que falha fica no histórico com o motivo, é avisada na tela e é tentada de novo uma hora depois.
3. **Pasta.** A padrão é "Cópias de segurança", dentro da pasta de dados; pode ser outro disco ou uma pasta sincronizada com a
   nuvem. A tela lembra que uma cópia no mesmo computador se perde junto com ele.
4. **Limpeza.** Passado o limite, as automáticas mais antigas são apagadas, só as que o próprio controle gravou. As manuais nunca são
   apagadas.
5. **Conferência.** Cada cópia é o próprio banco, gravado de forma consistente e conferido depois: integridade e versão. Uma cópia que
   não passa é apagada e registrada como falha.
6. **Histórico comum.** As últimas 30 cópias, inclusive as que falharam, aparecem na tela. As cópias manuais feitas pelo LabelStudio
   também são conferidas e entram no histórico.
7. **Restauração.** Pede "Restaurar cópias de segurança e mudar a pasta de dados", que os funcionários não têm por padrão; quem não
   tem pode pedir a autorização de quem tenha. Cópias de uma versão mais nova são recusadas, e os dois aplicativos recusam restaurar
   com o outro aberto. Depois da confirmação, o aplicativo reinicia; na abertura, a cópia é conferida de novo, os dados atuais são
   guardados como "antes da restauração" e trocados pelos da cópia.
8. **Permissões.** "Fazer cópias de segurança" vem marcada para os funcionários; mudar a agenda pede "Mudar as configurações da
   loja".

## 12. Início e relatórios

Indicadores: produtos, variações, estoque baixo, sem estoque, vendas e valor do dia e do mês, descontos do mês, a receber, clientes e
mais vendidos. "Dia" e "mês" são os do horário local.

Relatórios com filtros e exportação: vendas por período, produto, cliente e modalidade; mais e menos vendidos; produtos parados;
posição de estoque com valor a custo e a venda; abaixo do mínimo; movimentações; descontos; recebidas e pendentes. Margens são
identificadas como estimativa, sem valor contábil ou fiscal.

Decisões da implementação:

1. **Início.** É a primeira tela, para todos.
   - Os números do estoque e dos cadastros aparecem para todos. "Abaixo do mínimo" e "Sem estoque" levam ao estoque já filtrado.
   - Vendas e valores do dia e do mês, descontos do mês, o que falta receber e os cinco mais vendidos do mês aparecem só para quem
     pode ver relatórios.
   - Vendas canceladas não contam. Devoluções descontam do valor e da quantidade.
   - Os números são refeitos quando outra pessoa entra.
2. **Doze relatórios, em dois grupos.**
   - Vendas: por dia, por produto, por cliente e por modalidade; mais e menos vendidos; descontos; recebidas e pendentes.
   - Estoque: posição; abaixo do mínimo; produtos parados; movimentações.
   - O período começa em "este mês". A posição e o abaixo do mínimo mostram o momento em que foram gerados.
   - Os relatórios por produto podem ser filtrados por categoria, inclusive "sem categoria".
   - Linhas de total ao fim, quando a soma faz sentido.
3. **Custos.**
   - Colunas de custo, lucro e margem só aparecem para quem pode ver custos.
   - Nas vendas, vale o custo gravado no momento de cada venda. Na posição de estoque, vale o custo atual.
   - Os relatórios com custo trazem a nota de que são estimativas, sem valor contábil ou fiscal.
   - Um total que dependeria de um item sem custo fica em branco, para não parecer completo.
4. **Permissões.** Ver relatórios exige a permissão "Ver relatórios". Salvar em planilha exige "Importar e exportar", ou a
   autorização de quem a tenha. O serviço confere as duas.
5. **Planilha e papel.**
   - A planilha segue o padrão das exportações (seção 10), com a linha de totais.
   - A impressão usa a janela de impressão do Windows, e por ela também sai em PDF.
   - O cabeçalho do papel traz o logotipo, o nome, o CNPJ, o telefone e o endereço da loja.
   - Seguem o título, o período ou o momento, e quando e por quem o relatório foi gerado.
   - Relatórios largos usam letra menor.
6. **Nada é apagado para relatar.**
   - As movimentações saem uma a uma, com as entradas e as saídas somadas à parte.
   - Produtos parados mostram a última venda, ou "Nunca vendido".

## 13. Configurações

Dados da loja (o nome é o mesmo das etiquetas), logotipo, limite de desconto, venda sem estoque, modalidades aceitas, código
interno para produtos sem código de barras, tema e pasta de dados. Só administradores veem a tela, e o serviço confere a
permissão. A cópia de segurança tem tela própria (seção 11).

1. Dados e regras são gravados juntos, ao salvar, com todos os erros apontados de uma vez: nome obrigatório, CNPJ pelo dígito
   verificador, telefones com DDD, limite de 0% a 100% e ao menos uma modalidade. Logotipo, tema e pasta valem na hora.
2. As regras novas valem a partir da venda seguinte. Desligar uma modalidade não muda as vendas já registradas.
3. O logotipo é reduzido e guardado no banco, para entrar na cópia de segurança, e sai no cabeçalho dos relatórios.
4. Alterações não gravadas são descartadas quando outra pessoa entra, como as janelas abertas (seção 14, item 8).

## 14. Usuários e permissões

Controle de quem usa o StockManager e do que cada pessoa pode fazer, pedido depois da primeira versão desta especificação.

1. Enquanto não houver usuário, nada é controlado e o LabelStudio funciona como sempre. Na primeira abertura, o StockManager pede para
   criar o administrador da loja e mostra um código de recuperação.
2. Duas funções. O **administrador** pode tudo. O **funcionário** faz o que a loja liberar, na tela "Usuários e permissões".
3. O que o funcionário faz desde o início: registrar vendas e recebimentos, entradas de estoque, cadastrar clientes e fazer cópias de
   segurança.
4. O que pode ser liberado ao funcionário, ação por ação: ver custos e margens, cadastrar e alterar produtos e categorias, desativar e
   excluir produtos, saídas e ajustes de estoque, cancelar vendas e registrar devoluções, descontos acima do limite, excluir clientes,
   cadastrar e alterar fornecedores, lançar, pagar e cancelar contas a pagar, relatórios, importar e exportar. Sem a permissão de contas
   a pagar, o módulo A Pagar fica escondido e as listas e fichas de fornecedores não mostram o que a loja deve a eles.
5. Exclusivo dos administradores: configurações, usuários e permissões, restauração de cópias e mudança da pasta de dados.
6. Sem a permissão, a tela pede o usuário e a senha de alguém que a tenha. A autorização vale só para aquela ação, com as janelas que
   ela abrir, e fica registrada com os dois nomes.
7. As permissões são conferidas pelos serviços, e não só pelas telas: uma ação sem permissão é recusada mesmo se uma tela esquecer de
   pedir autorização.
8. O StockManager só abre depois de alguém entrar. Ele bloqueia a janela parada depois de 30 minutos; o tempo é escolhido pela loja, e
   o bloqueio pode ser desligado. Quem volta digita a senha e encontra tudo como deixou. Se entrar outra pessoa, as janelas abertas
   são fechadas sem salvar.
9. O LabelStudio continua abrindo e imprimindo sem senha. Pedem autorização:
   - cadastrar, alterar, duplicar e excluir produtos;
   - fazer cópias de segurança;
   - restaurar cópias;
   - mudar a pasta de dados.

   O nome da loja passa a ser alterado só no StockManager.
10. Senhas:
    - Têm pelo menos 6 caracteres e não podem ser o nome de usuário.
    - São guardadas só como resumo PBKDF2-SHA256, com sal e 210 mil iterações.
11. Erros de senha:
    - Depois de 5 erros seguidos, é preciso esperar 1, 2, 4, 8 e no máximo 15 minutos.
    - A mensagem de erro não revela se o usuário existe.
12. Senha esquecida:
    - O administrador usa o código de recuperação, que vale uma vez e é trocado a cada uso.
    - O funcionário pede a um administrador para trocar a senha.
13. Regras das contas:
    - Sempre resta pelo menos um administrador ativo.
    - Ninguém desativa a própria conta nem deixa de ser administrador.
    - Usuários não são excluídos, só desativados, para que o histórico continue com os nomes.
14. É controle de operação da loja, não proteção do arquivo. Quem usa a conta do Windows onde os dados estão consegue copiar ou abrir o
    banco com outros programas. Para proteger o arquivo, use contas do Windows separadas e a criptografia de disco do próprio Windows.

## 15. Interface

WPF no mesmo estilo do LabelStudio, em português, com cores simples: branco, cinza e um único azul. Uma barra de módulos no alto,
na ordem do sistema que a loja usava: Início, Produtos (e Categorias, quando ligadas), Vendas (Nova venda e Vendas realizadas),
Clientes, Consultas (Estoque atual, Entradas e saídas e Relatórios), Etiquetas e Ajustes (Configurações, Usuários, Cópias de segurança
e Importar e exportar). Alt e o número abrem o módulo; cada módulo volta à última aba usada. As telas sem permissão para o usuário
não aparecem. À direita da barra ficam o menu do usuário (trocar a senha, usuários e permissões, novo código de recuperação), Bloquear
e Sair. O LabelStudio mantém a navegação lateral.
Listas com pesquisa, filtros e páginas; uso completo pelo teclado; nomes acessíveis em todos os controles; tema claro e escuro; de
1000 × 640 para cima, com rolagem quando a janela é baixa.

## 16. Entrega

1. Um passo de cada vez, compilando e testando, com os testes do LabelStudio sempre passando: estrutura e integração; produtos e
   estoque; clientes e vendas; CSV e cópia; início e relatórios; testes finais e publicação.
2. Testes com xUnit: regras sem banco em `StockManager.UnitTests`; banco em disco, dois aplicativos ao mesmo tempo, atualização a
   partir da 1.0.0 e telas reais em `StockManager.IntegrationTests`.
3. Um instalador com os dois executáveis, para que estejam sempre na mesma versão. Atualizar ou remover não toca nos dados.

## 17. Aceitação

Um teste automatizado percorre o caminho completo: criar o administrador e um funcionário; criar categoria; criar produto com grade, custo, preço e estoque inicial; receber o
pedido de etiqueta no LabelStudio e imprimir no simulador; cadastrar cliente; vender vários itens com desconto e pagamento dividido;
conferir saldo, histórico e relatórios; devolver e cancelar, com a autorização de um administrador; exportar e importar; copiar,
restaurar e reabrir com os dados intactos.
