# StockManager: guia de uso

O StockManager cuida de produtos, estoque, clientes, fornecedores, contas e do registro das vendas da loja. Ele vem junto com o
LabelStudio, que imprime as etiquetas, e os dois usam os mesmos dados: um produto cadastrado em um aparece no outro.

Para a rotina de estoque de uma loja física (o que comprar, quando pedir, como contar e como pagar os fornecedores), veja também
[Estoque e contas na loja física](estoque-na-loja-fisica.md).

O StockManager **registra** como cada venda foi paga. Ele não cobra, não gera PIX nem boleto, não passa cartão e não emite nota fiscal.

- [A janela](#a-janela)
- [Só o essencial é obrigatório](#só-o-essencial-é-obrigatório)
- [Primeiro acesso](#primeiro-acesso)
- [Funcionários e permissões](#funcionários-e-permissões)
- [Produtos e estoque](#produtos-e-estoque)
- [Etiquetas](#etiquetas)
- [Vendas](#vendas)
- [Clientes](#clientes)
- [Fornecedores](#fornecedores)
- [Contas a receber e carnê](#contas-a-receber-e-carnê)
- [Contas a pagar](#contas-a-pagar)
- [Caixa](#caixa)
- [Início e consultas](#início-e-consultas)
- [Planilhas](#planilhas)
- [Cópias de segurança](#cópias-de-segurança)
- [Atalhos de teclado](#atalhos-de-teclado)
- [O que ele não faz](#o-que-ele-não-faz)

## A janela

A barra do alto tem os módulos na ordem do sistema em planilha que a loja usava: **Início**, **Produtos**, **Vendas**, **Clientes**,
**Fornecedores**, **A Receber**, **A Pagar**, **Consultas**, **Caixa**, **Etiquetas** e **Ajustes**. <kbd>Alt</kbd>+<kbd>1</kbd> a
<kbd>Alt</kbd>+<kbd>9</kbd> abrem os nove primeiros, e <kbd>Alt</kbd>+<kbd>0</kbd> abre Etiquetas. Os módulos com mais de uma tela
mostram abas logo abaixo:

| Módulo | Abas |
| --- | --- |
| Produtos | Produtos e, se a loja organizar os produtos em categorias, Categorias |
| Vendas | Nova venda e Vendas realizadas |
| Consultas | Estoque atual, Entradas e saídas e Relatórios |
| Ajustes | Configurações, Usuários, Cópias de segurança e Importar e exportar |

Cada módulo volta à última aba usada. Uma aba que a pessoa não tem permissão para usar não aparece. À direita, no alto, ficam o nome
de quem está usando, que abre o menu do usuário, e os botões **Bloquear** e **Sair**.

As cores seguem o tema do Windows. Para deixar sempre claro ou sempre escuro, use **Tema** em **Ajustes > Configurações**.

Toda lista tem o botão **Exportar**, que grava em planilha o que a tela mostra, com a pesquisa e os filtros escolhidos. Veja
[Planilhas](#planilhas).

## Só o essencial é obrigatório

O lojista preenche o que usa. O resto fica em branco e pode ser completado depois.

| Cadastro ou lançamento | O que é obrigatório |
| --- | --- |
| Produto | Nome e preço de venda |
| Cliente e fornecedor | Só o nome |
| Conta a pagar | Valor e vencimento; fornecedor, descrição e número da nota são opcionais |
| Entrada, saída ou ajuste de estoque | A quantidade; o motivo é opcional, porque o tipo já diz o essencial |
| Abertura do caixa | O troco; de onde ele veio é opcional |
| Reforço, sangria e despesa do caixa | O valor; a descrição é opcional |
| Devolução | Os itens e as quantidades; o motivo é opcional |
| Cancelamento de venda e estorno | A justificativa, que fica no histórico |

O que for informado é conferido: CPF e CNPJ pelos dígitos verificadores, telefone com DDD, e-mail e estado pela sigla.

## Primeiro acesso

1. Abra o **StockManager** pelo atalho na área de trabalho ou no menu Iniciar.
2. Crie o administrador da loja: nome, usuário e senha. A senha tem pelo menos 6 caracteres e não pode ser igual ao usuário.
3. Anote o **código de recuperação** que aparece em seguida e guarde-o longe do computador. Com ele, o administrador troca a
   senha esquecida. Cada código vale uma vez, e um novo é mostrado depois do uso.
4. Abra **Ajustes > Configurações** e preencha os dados da loja. O nome é o mesmo das etiquetas e do comprovante, e o logotipo sai
   no cabeçalho dos relatórios.

Enquanto o StockManager não tiver usuários, o LabelStudio funciona como sempre. Depois do primeiro usuário, o LabelStudio continua
abrindo e imprimindo sem senha, mas pede autorização para alterar produtos, fazer ou restaurar cópias e mudar a pasta de dados.

## Funcionários e permissões

Em **Ajustes > Usuários**, ou em **Usuários e permissões** no menu do usuário, clique em **Novo usuário**.

| Quem | O que pode |
| --- | --- |
| Administrador | Tudo, inclusive configurações, usuários, restauração de cópias e mudança da pasta de dados |
| Funcionário, desde o início | Registrar vendas e recebimentos, abrir e fechar o caixa, entradas de estoque, cadastrar clientes e fazer cópias de segurança |
| Funcionário, se a loja liberar | Ver custos e margens, alterar produtos e categorias, desativar e excluir produtos, saídas e ajustes de estoque, devoluções, cancelamentos e estornos de recebimento, descontos acima do limite, excluir clientes, cadastrar e alterar fornecedores, contas a pagar, relatórios, importar e exportar |

Marque o que liberar e clique em **Salvar permissões**. Quando alguém tenta algo que não pode, a tela pede o usuário e a senha de quem
pode. A autorização vale só para aquela ação e fica registrada com os dois nomes, por exemplo "Davi, autorizado por Carla".

O funcionário que não pode ver custos não vê a coluna Compra nem os campos de compra e de lucro em Produtos. Sem a permissão de contas
a pagar, o módulo **A Pagar** não aparece, e as listas de fornecedores escondem quanto a loja deve a cada um.

O StockManager bloqueia a janela parada depois de 30 minutos; o tempo é escolhido em **Ajustes > Usuários**. Quem volta digita a
senha e encontra tudo como deixou. Se entrar outra pessoa, as janelas abertas são fechadas sem salvar.

Usuários não são excluídos, só desativados, para que o histórico continue com os nomes.

## Produtos e estoque

A tela **Produtos** tem a lista no alto e o formulário embaixo, como no sistema em planilha.

**Procurar.** Digite parte do nome, o código ou o código de barras, ou passe o produto no leitor. Os filtros ao lado separam por
marca, fornecedor, situação (ativos ou desativados) e estoque (com estoque, abaixo do mínimo ou sem estoque). Clicar em um produto
da lista mostra os dados dele no formulário.

**Cadastrar.**

1. Clique em **Novo** (<kbd>Ctrl</kbd>+<kbd>N</kbd>). O cursor vai para o código de barras.
2. Leia o código de barras da etiqueta do fornecedor ou deixe em branco: se a loja gera códigos, o programa cria um.
3. Preencha nome, unidade, marca, fornecedor e os valores. O fornecedor digitado entra sozinho no cadastro de **Fornecedores**, sem
   repetir o mesmo nome escrito de outro jeito:
   - **Compra (R$)** e **% de lucro**: digitar a porcentagem calcula o varejo, e digitar o varejo mostra a porcentagem;
   - **Varejo (R$)**: o preço de etiqueta;
   - **Atacado (R$)** e **Atacado a partir de**: com uma quantidade, o preço de atacado vale sozinho no caixa a partir dela; sem
     quantidade, quem está no caixa escolhe quando usar o atacado.
4. Em **Estoque inicial**, digite quantas peças chegaram e, se quiser, o **Nº da nota fiscal**. A conta "estoque atual + compras =
   estoque final" aparece ao lado.
5. Clique em **Cadastrar**.

Para cadastrar vários produtos parecidos, marque **Não limpar campos**: depois de cadastrar, o formulário continua preenchido, menos
o código de barras, pronto para o próximo.

**Alterar.** Escolha o produto na lista, mude o que precisar e clique em **Alterar**. O campo **Compras** soma ao estoque o que chegou,
com o número da nota fiscal. Para tirar peças, marque **Retirar**. Se o formulário tiver alterações sem gravar, ele avisa antes de
trocar de produto. Se o produto for alterado em outra janela ou no LabelStudio enquanto você digita, o formulário avisa em vez de
gravar por cima: clique em **Novo** e escolha o produto de novo.

**Excluir.** Marque os produtos na lista e clique em **Excluir**. Um produto que já foi vendido ou movimentado não some: ele é
desativado, para que o histórico continue. Desativar e reativar ficam em **Mais ações**.

**Tamanhos e cores.** Para roupas com grade, clique em **Tamanhos, cores e foto…**. Na janela do cadastro completo:

- marque **Este produto tem tamanhos ou cores**, digite os tamanhos e as cores separados por vírgula e clique em
  **Gerar combinações**. Cada combinação tem código, código de barras e estoque próprios;
- preço, compra e estoque mínimo valem para todas. Para mudar o preço de uma delas, preencha o preço na linha dela;
- ali também ficam a foto, a promoção e, se a loja usar, a categoria.

Em um produto com grade, o formulário mostra o estoque somado de todos os tamanhos e cores, e a compra é registrada em **Entrada de
estoque…**, com a quantidade de cada um.

**Mais ações.** Registrar entrada, saída ou ajuste de saldo, ver as movimentações, duplicar e desativar. O mesmo menu aparece com o
botão direito na lista. O ajuste é para quando a contagem não bate: você informa quanto há, e o programa registra a diferença.

**Entrada de mercadoria.** Na **Entrada de estoque**, o tipo **Compra ou reposição** pede, além da quantidade, o **Fornecedor** (já
vem o do cadastro do produto), o **Custo de cada peça** como está na nota (só para quem vê custos) e o **Nº da nota fiscal**. A janela
mostra o total da entrada para conferir com a nota. Com isso, a ficha do fornecedor mostra o que veio dele, quanto custou e quando.

**Categorias.** São opcionais. Para usá-las, marque **Organizar os produtos em categorias** em **Ajustes > Configurações**: aparecem
a aba Categorias, o filtro e a coluna.

**Acompanhar.** Em **Consultas**, a aba **Estoque atual** mostra o saldo de cada tamanho e cor e destaca o que está abaixo do mínimo
ou zerado. A aba **Entradas e saídas** mostra cada compra, saída, venda, devolução e ajuste, com o número da nota fiscal, o saldo
depois dele e quem fez, e filtra pelo período. Nenhuma movimentação é apagada: um erro se corrige com outra movimentação.

## Etiquetas

O módulo **Etiquetas** monta a lista do que imprimir. O LabelStudio imprime, com os modelos e as impressoras dele.

1. Leia o código de barras ou pesquise o produto, digite quantas etiquetas e tecle <kbd>Enter</kbd>. Em **Produtos** e em
   **Estoque atual**, o botão **Etiquetas** traz para a lista os produtos marcados.
2. Confira as quantidades. **Uma de cada** e **Igual ao estoque** preenchem tudo de uma vez. Cada linha aceita até 2.000 etiquetas.
3. Se quiser, marque **Sem o preço de varejo**, **Sem o preço de atacado** ou **Usar o preço promocional**.
4. Clique em **Imprimir no LabelStudio** (<kbd>F2</kbd>). Ele abre com as etiquetas preenchidas: escolha o modelo, a folha ou o
   rolo, confira na visualização e imprima.

A lista enviada sai da tela. Para mandar de novo ou corrigir, clique em **Recuperar a lista** no aviso que aparece. Se o LabelStudio
estiver com uma janela aberta, o pedido espera: termine o que estava fazendo e clique em **Receber**.

Os modelos de etiqueta podem ter o campo **Preço de atacado**. Para criar ou mudar modelos, use **Abrir o LabelStudio sem enviar a
lista**.

## Vendas

**Registrar.** Abra **Vendas > Nova venda**, que funciona como o caixa. Também há o botão **Nova venda** no Início, em Vendas realizadas
e na ficha do cliente.

1. Leia o código de barras ou pesquise o produto e tecle <kbd>Enter</kbd>. Para várias peças iguais, digite a **Quantidade** antes.
2. Marque **Atacado** para vender pelo preço de atacado. Sem marcar, ele vale sozinho a partir da quantidade do cadastro.
3. Para pôr o nome do cliente na venda, clique em **Cliente** (<kbd>F3</kbd>). Sem cliente, a venda fica como "Consumidor não
   identificado".
4. Clique em **Finalizar** (<kbd>F2</kbd>). Na janela **Finalizar venda**:
   - escolha a forma de pagamento;
   - no dinheiro, digite o **Valor entregue pelo cliente** para ver o **Troco**;
   - no cartão de crédito, escolha as **Parcelas**; no boleto e no fiado, o **Vencimento**; no cheque, o **Bom para** e se já foi
     recebido;
   - no **Carnê**, escolha as **Parcelas do carnê** e o **Primeiro vencimento**. A janela mostra o valor de cada parcela e as datas,
     uma por mês. Carnê e fiado ficam no nome do cliente: se a venda ainda não tiver cliente, clique em **Escolher cliente**;
   - para pagar com mais de uma forma, clique em **Dividir o pagamento em mais de uma forma**. Cada forma tem o valor e o quanto já
     foi recebido; o que faltar fica para receber depois;
   - o **Desconto na venda** pode ser em porcentagem ou em reais. Acima do limite da loja (10%, se não for mudado em
     Configurações), a venda pede a autorização de quem pode conceder.
5. Clique em **Concluir venda**. O estoque baixa na hora.

A janela **Venda N concluída** mostra o total e o troco. Numa venda no carnê, **Imprimir carnê** imprime as parcelas para o cliente
levar; na folha A4, cada parcela tem o canhoto que fica na loja. O mesmo botão está no detalhe da venda e em **A Receber**. **Imprimir comprovante** imprime pela janela de impressão do Windows, em
qualquer impressora ou em PDF. O comprovante é um documento sem valor fiscal. **Nova venda** começa outra. Depois, **Imprimir o
comprovante**, na tela do caixa, imprime de novo o da última venda. O papel (bobina de 80 mm, bobina de 58 mm ou folha A4) e a
mensagem no fim do comprovante são escolhidos em **Ajustes > Configurações**.

Formas aceitas: PIX, dinheiro, cartão de crédito e de débito, boleto, transferência, depósito, carnê, cheque e fiado, além de outras.
Quais aparecem na venda é escolhido em **Ajustes > Configurações**. Nas que não são
cartão nem dinheiro, há um campo para o identificador, como o do PIX. De cartão, só a forma e, no crédito, as parcelas são anotadas:
o número do cartão nunca é pedido nem guardado.

**Receber o que ficou pendente.** Use o módulo **A Receber**, explicado abaixo, ou o botão **Receber** no detalhe da venda e na ficha
do cliente.

**Devolução, cancelamento e comprovante.** Em **Vendas > Vendas realizadas**, selecione a venda:

- **Registrar devolução**: escolha os itens e as quantidades e, se quiser, o motivo. Os itens voltam ao estoque. Os marcados como
  avariados voltam e saem em seguida como avaria, para não serem vendidos de novo.
- **Cancelar venda**: informe a justificativa. O que não foi devolvido volta ao estoque.
- **Comprovante**: imprime de novo o comprovante da venda.

Vendas nunca são apagadas. Uma venda cancelada continua na lista, com o motivo e quem autorizou.

## Clientes

Cadastre só o que a loja precisa: o nome basta. CPF e CNPJ são conferidos pelos dígitos verificadores, e o mesmo documento não é
cadastrado duas vezes. A **Ficha** mostra as compras, o total comprado e o que falta receber.

Se um cliente pedir para ter os dados apagados, selecione-o e clique em **Excluir**. Sem compras, o cadastro some. Com compras, os
dados pessoais são apagados e as vendas ficam como "Cliente removido". Isso não pode ser desfeito.

## Fornecedores

O módulo **Fornecedores** guarda quem vende para a loja. Só o nome é obrigatório; os demais campos ajudam no dia a dia:

- **Razão social** e **CNPJ ou CPF**, como estão na nota fiscal. O CPF serve para quem compra de costureiras e artesãos;
- **Contato**: o vendedor ou representante, telefone, WhatsApp e e-mail;
- **Condições de pagamento**, como "30/60/90 dias", que aparecem ao lançar uma conta desse fornecedor;
- **Prazo de entrega**: quantos dias entre o pedido e a chegada. Ele diz quando pedir de novo, antes de a mercadoria acabar.

A lista mostra o contato, as condições, quantos produtos são dele, a última compra e, para quem cuida das contas, quanto falta pagar
a ele. Os filtros separam ativos e inativos e os que entregaram mercadoria num período.

A **Ficha** reúne, para o período escolhido (este ano, se não mudar), os produtos dele com o saldo, as entradas de mercadoria com a
nota e o custo, e as contas, inclusive as em aberto de fora do período. Dali mesmo dá para **Lançar conta**, **Pagar** e exportar as
compras e as contas.

**Excluir** apaga o fornecedor que nunca foi usado. Quem tem produtos, compras ou contas é só desativado: deixa de aparecer nas
escolhas e o histórico continua. Para usá-lo de novo, altere o cadastro e marque **Ativo**.

## Contas a receber e carnê

O módulo **A Receber** lista cada parcela que ficou para depois: as do carnê, o fiado, o boleto, o cheque para depois e o que faltou
receber numa venda. Os quadros do alto somam as parcelas, o que já foi recebido, o que falta e o que está vencido.

- **Filtrar.** Pesquise pelo nome do cliente ou pelo número da venda. Os filtros separam por situação (em aberto, no prazo, vencidas,
  pagas em parte, recebidas ou todas), pela forma de pagamento e pelo vencimento: hoje, próximos 7 ou 30 dias, este mês, o próximo,
  o passado, o ano ou datas escolhidas.
- **Receber.** Marque uma ou mais parcelas e clique em **Receber**. Informe o **Valor pago**, o dia e a forma. Um valor menor que o
  total paga primeiro as parcelas que vencem antes, e o que sobra fica como pagamento parcial; a janela explica o que o valor quita
  antes de gravar. Depois, o aviso oferece **Imprimir comprovante**. O dinheiro recebido entra no caixa aberto.
- **Estornar.** Se um recebimento foi lançado por engano, selecione a parcela, clique em **Estornar** e informe o motivo. O
  recebimento continua registrado, marcado como estornado, e a parcela volta a ficar em aberto. Estornar pede a mesma permissão de
  cancelar vendas.
- **Carnê**, **Comprovante** e **Ver venda** imprimem o carnê, imprimem o comprovante do último recebimento da parcela e abrem a
  venda.

Se uma devolução diminuir o valor de uma venda a prazo, a diferença sai das últimas parcelas: o cliente termina de pagar antes.
Recebimentos não são apagados, nem por fora do programa. **Exportar** grava as parcelas da tela em planilha.

## Contas a pagar

O módulo **A Pagar** guarda o que a loja deve: as notas dos fornecedores e as despesas, como aluguel, energia, internet, salários,
impostos, contador e as tarifas do banco e da maquininha. Os quadros do alto somam as contas, o que já foi pago, o que falta e o que
está vencido.

**Lançar.** Clique em **Nova conta** (<kbd>Ctrl</kbd>+<kbd>N</kbd>). Só o valor e o vencimento são obrigatórios.

- **Fornecedor**: opcional. Contas como energia e aluguel podem ficar sem ele. **Novo** cadastra um fornecedor sem sair da janela.
- **Categoria**: mercadorias, aluguel, energia, água, telefone, salários, impostos, serviços, tarifas, propaganda, empréstimos ou
  outras. Sem descrição, a conta aparece com o nome da categoria.
- **Parcelas**: uma nota de R$ 900,00 em 3 vezes vira três contas de R$ 300,00. **Dividir o valor entre as parcelas** reparte o
  total, com os centavos que sobram nas primeiras; **Repetir o valor em cada parcela** serve para despesas fixas, como o aluguel do
  ano em 12 contas iguais. Os vencimentos podem ser todo mês no mesmo dia (no último dia, para meses mais curtos) ou a cada 30, 15 ou
  7 dias. A janela mostra cada parcela antes de gravar.

**Pagar.** Marque uma ou mais contas e clique em **Pagar**. Informe o valor, o dia e a forma. Um valor menor que o total paga primeiro
as que vencem antes, e o resto fica em aberto; a janela explica o que o valor quita. No dinheiro, marque **O dinheiro saiu da gaveta do
caixa** para que o pagamento entre como despesa no caixa aberto, e a conferência da gaveta continue certa.

**Corrigir.** **Alterar** muda o fornecedor, a categoria, os textos, o vencimento ou o valor, sem perder os pagamentos. **Estornar**
desfaz um pagamento lançado por engano, com o motivo; ele continua registrado, marcado como estornado. Se o dinheiro tinha saído da
gaveta e voltou, lance um reforço no caixa. **Cancelar conta** serve para a conta lançada por engano ou desistida; uma conta com
pagamento precisa ser estornada antes. Contas e pagamentos nunca são apagados.

**Acompanhar.** Os filtros separam por situação (em aberto, a vencer, vencidas, pagas em parte, pagas, canceladas ou todas), por
fornecedor, por categoria e por período, que pode ser do vencimento, do pagamento ou do lançamento. O **Início** avisa as contas
vencidas e as que vencem nos próximos 7 dias. **Exportar contas** grava a lista da tela, e **Exportar pagamentos**, os pagamentos
feitos no período, para conferir com o extrato do banco.

## Caixa

O módulo **Caixa** confere o dinheiro da gaveta, como no sistema em planilha.

1. **Abrir.** Clique em **Abrir o caixa** e conte o troco que está na gaveta. Se quiser, diga de onde veio, por exemplo "Sobra do
   caixa anterior". O valor que ficou no último fechamento já vem preenchido.
2. **Durante o dia.** As vendas e os recebimentos entram sozinhos. Lance à parte o que mexe na gaveta:
   - **Reforço**: dinheiro posto na gaveta, como troco trazido do banco;
   - **Sangria**: dinheiro tirado da gaveta para guardar ou depositar;
   - **Despesa**: conta paga com o dinheiro da gaveta. A descrição é opcional. Uma conta lançada em **A Pagar** e paga em dinheiro
     entra aqui sozinha, quando se marca que o dinheiro saiu da gaveta.
   Os quadros mostram o troco inicial, as entradas e saídas em dinheiro e quanto **deve haver na gaveta**. Ao lado, o que entrou em
   cada forma de pagamento, as vendas e o que foi vendido a prazo.
3. **Fechar.** Clique em **Fechar o caixa**, conte o dinheiro e informe o total. A janela mostra se sobrou ou faltou, e quanto
   fica na gaveta para o dia seguinte. **Imprimir resumo** imprime a conferência.

Os caixas anteriores ficam guardados para consulta e listados embaixo, do mais recente ao mais antigo, com o esperado, o contado e a
diferença. **Abertos em** escolhe o período, como esta semana ou o mês passado, e **Mostrar mais caixas** traz os mais antigos.
**Ver detalhes** (ou clique duplo) abre um caixa fechado com a conta da gaveta, o que entrou em cada forma de pagamento, os
lançamentos e as observações, e **Imprimir resumo** imprime de novo a conferência. **Exportar caixas** e **Exportar lançamentos**
gravam em planilha os caixas do período e os reforços, sangrias e despesas deles.
Só um caixa fica aberto por vez, e caixas e lançamentos não são apagados. Uma devolução em dinheiro não sai sozinha da conta da gaveta: lance uma sangria com o valor devolvido.

Para que nenhuma venda fique fora da conferência, ligue **Vender só com o caixa aberto** em **Ajustes > Configurações**. Com ela
ligada, a tela de venda avisa quando o caixa está fechado e leva até ele.

## Início e consultas

O **Início** mostra os produtos, o que está abaixo do mínimo e sem estoque e os clientes, as parcelas vencidas e as que vencem nos
próximos 7 dias e, para quem opera o caixa, se ele está aberto e quanto deve haver na gaveta. Para quem cuida das contas a pagar,
mostra as vencidas e as que vencem nos próximos 7 dias, com o atalho **Ver contas**. Os 7 dias contam hoje, e os atalhos **Cobrar**,
**Ver parcelas** e **Ver contas** abrem a lista já filtrada, com as mesmas contas do quadro. Para quem pode ver relatórios, mostra
também as vendas do dia e do mês, os descontos, o que falta receber e os mais vendidos do mês.

Em **Consultas > Relatórios** há doze relatórios:

| Grupo | Relatórios |
| --- | --- |
| Vendas | Vendas por dia, por produto, por cliente e por modalidade; mais vendidos; menos vendidos; descontos; recebidas e pendentes |
| Estoque | Posição de estoque; abaixo do mínimo; produtos parados; movimentações |

Escolha o período e, se a loja usar categorias, a categoria. **Exportar…** grava uma planilha, e **Imprimir…** usa a janela de
impressão do Windows, por onde também sai em PDF. Custos e margens só aparecem para quem pode vê-los e são estimativas, sem valor
contábil ou fiscal.

## Planilhas

Cada parte do programa sai em planilha do Excel (`.xlsx`), para detalhar no Excel, no LibreOffice ou no Google Planilhas. Os valores
saem como números e as datas como datas, prontos para somar, filtrar e fazer gráficos; códigos de barras e códigos com zero à esquerda
ficam como texto. O botão **Exportar** de cada tela grava o que ela mostra, com a pesquisa e os filtros escolhidos:

| Tela | Planilhas |
| --- | --- |
| Produtos e Estoque atual | Os produtos e o saldo de cada tamanho e cor, com os custos para quem pode vê-los |
| Entradas e saídas | As movimentações do período, com o fornecedor e o custo das compras |
| Vendas realizadas | As vendas e, em **Exportar itens**, os itens vendidos |
| Clientes e Fornecedores | Os cadastros |
| Ficha do fornecedor | As compras e as contas dele no período |
| A Receber | As parcelas, com o recebido, o que falta e os dias de atraso |
| A Pagar | As contas e, em **Exportar pagamentos**, os pagamentos do período |
| Caixa | Os caixas do período e os reforços, sangrias e despesas deles |

Em **Ajustes > Importar e exportar**:

- **Exportar…** grava produtos, categorias, clientes, fornecedores e estoque, ou, para um período, vendas, itens vendidos,
  pagamentos, movimentações, compras, contas a receber, recebimentos, contas a pagar, contas pagas, caixas e lançamentos do caixa.
  As contas a pagar só saem para quem cuida delas, e os caixas, para quem opera o caixa.
- **Importar…** produtos, categorias ou clientes, de uma planilha do Excel (`.xlsx`) ou CSV:
  1. Use **Baixar o modelo…**, que já vem em `.xlsx`, ou uma planilha sua: as colunas são associadas pelo nome e podem ser trocadas.
     Na planilha do Excel, o programa acha sozinho a aba e a linha do cabeçalho, mesmo com um título em cima, e mostra qual usou.
     No modelo, as colunas de códigos, CPF, CNPJ e telefones já estão como texto, para o Excel não tirar os zeros. A planilha de estoque
     do sistema antigo da loja é reconhecida como está: código de barras, nome do produto, marca, fornecedor, estoque, unidade,
     valores de compra, varejo e atacado, quantidade para atacado, estoque mínimo e outras informações. As colunas de totais e de
     situação ficam de fora, porque o programa calcula esses valores.
  2. Escolha se quer incluir os novos, atualizar os cadastrados ou os dois.
  3. Confira a prévia, que mostra linha a linha o que é novo, o que muda e o que tem erro.
  4. Clique em **Importar**. Nada é gravado enquanto houver erro, e uma importação vale inteira ou não vale.

Uma planilha exportada de produtos pode voltar pela importação; se nada mudou, a prévia diz que não há nada para gravar.

## Cópias de segurança

Em **Ajustes > Cópias de segurança**:

- **Fazer uma cópia agora…** grava todos os dados em um arquivo `.lsbackup` e confere a cópia logo depois. Prefira um pen drive ou
  uma pasta sincronizada com a nuvem.
- As **cópias automáticas** saem uma vez por dia, ou por semana, enquanto o StockManager estiver aberto. As 15 mais recentes são
  mantidas, se você não mudar.
- **Restaurar uma cópia…** é só para administradores. Feche o LabelStudio antes. Os dados atuais são guardados em "Cópias de
  segurança" antes da troca, e o StockManager reinicia com os dados da cópia.

Os dados ficam no próprio computador, em `%LOCALAPPDATA%\LabelStudio`. Não coloque essa pasta em uma pasta de rede: o banco de dados
não foi feito para ser usado por vários computadores ao mesmo tempo e pode ser danificado. Atualizar o programa não apaga nem troca
esses dados.

## Atalhos de teclado

| Tecla | O que faz |
| --- | --- |
| <kbd>Alt</kbd>+<kbd>1</kbd> a <kbd>Alt</kbd>+<kbd>9</kbd> e <kbd>Alt</kbd>+<kbd>0</kbd> | Abre um módulo, na ordem da barra do alto; <kbd>Alt</kbd>+<kbd>0</kbd> é Etiquetas |
| <kbd>Ctrl</kbd>+<kbd>N</kbd> | Novo cadastro; em Produtos, limpa o formulário para um produto novo |
| <kbd>Ctrl</kbd>+<kbd>F</kbd> | Pesquisar |
| <kbd>Enter</kbd> | Abrir o registro selecionado, confirmar a janela aberta ou, no caixa e em Etiquetas, acrescentar o produto |
| <kbd>F2</kbd> | No caixa, finalizar a venda; em Etiquetas, imprimir no LabelStudio |
| <kbd>F3</kbd> | No caixa, escolher o cliente |
| <kbd>Delete</kbd> | Excluir; no caixa e em Etiquetas, tirar da lista o item marcado |
| <kbd>Esc</kbd> | Fechar a janela aberta |
| <kbd>F5</kbd> | Atualizar os dados |
| <kbd>F1</kbd> | Mostrar todos os atalhos |

## O que ele não faz

- Não processa pagamentos: não se liga a bancos, maquininhas ou gateways, não gera PIX nem boleto e não guarda dados de cartão.
- Não emite nota fiscal nem faz escrituração. O comprovante não tem valor fiscal, e custos e margens são estimativas.
- Não é um sistema para vários computadores. Ele foi feito para um computador da loja, com os dois aplicativos no mesmo computador.
- As senhas controlam quem faz o quê na loja; não protegem o arquivo de dados. Quem usa a conta do Windows consegue copiar o banco.
  Para proteger o arquivo, use contas do Windows separadas e a criptografia de disco do Windows.
