# StockManager: análise do pedido e plano de integração

Documento de decisão: o que existe, o que o pedido original deixava em aberto ou em conflito, e como cada ponto foi resolvido. O pedido
revisado está em [especificacao.md](especificacao.md).

## 1. Diagnóstico do que existe

Solução `LabelStudio.sln`, .NET 10, C# 14, WPF, EF Core 10 com SQLite, CommunityToolkit.Mvvm, xUnit v3. Cerca de 29 mil linhas de C#.
Antes de qualquer mudança: compilação sem avisos, 514 testes unitários e 87 de integração passando.

| Camada | Situação | Consequência para o StockManager |
| --- | --- | --- |
| `Domain`, `Application` | Sem dependência de tela nem de banco | Já cumprem o papel de bibliotecas comuns; recebem as regras novas |
| `Infrastructure` | Um `DbContext`, uma migração, cópia e restauração | Continua única dona do esquema |
| `Barcode`, `Rendering` | Códigos de barras, desenho e prévia | Não mudam |
| `Desktop` | Telas do LabelStudio **e** controles, estilos e diálogos genéricos | A parte genérica precisa sair para ser compartilhada |
| `Product` | Registro plano: nome, código, preço, tamanho, cor, código de barras | Já equivale a uma variação vendável |

### Pontos que impediriam dois aplicativos no mesmo banco

Verificados no código e, os três primeiros, em um experimento com a mesma versão do SQLite:

1. **Cópias perdem o modo WAL.** O `VACUUM INTO` grava em modo `delete`; um banco restaurado passaria a travar leituras durante escritas.
2. **Restaurar com outro programa aberto falha.** O Windows recusa trocar o arquivo enquanto houver uma conexão.
3. **Escritas concorrentes são seguras** quando dentro de transação: 200 baixas simultâneas em 8 linhas deram o saldo exato.
4. **A trava de migração é apagada à força** no início, porque o código supõe uma única instância por pasta.
5. **As preferências são regravadas por inteiro** a cada mudança: um aplicativo desfaria o que o outro gravou.
6. **Gravar um produto sobrescreve todas as colunas**, o que apagaria saldo e custo se eles fossem apenas acrescentados à tabela.
7. **Abrir o LabelStudio com ele já aberto descarta os argumentos** da segunda abertura: não há como receber um pedido.

## 2. Análise do pedido original

**O que estava bom:** limites claros (sem integração financeira, sem segundo cadastro), prioridades explícitas, exigência de
transações, de histórico preservado e de entrega por etapas.

**Contradições resolvidas**

| No pedido | Conflito | Decisão |
| --- | --- | --- |
| Estrutura `Shared.*` e "reaproveite os projetos existentes" | `LabelStudio.Domain`, `Application` e `Infrastructure` já são essas bibliotecas | Manter os nomes; renomear 400 arquivos só traria risco |
| Cadastro só no StockManager e "não quebrar nada" | O LabelStudio já tem tela de produtos | A tela continua, como outra porta para o mesmo cadastro, com as mesmas regras |
| Código exclusivo e "preservar os dados" | A 1.0.0 aceita códigos vazios e repetidos | Os antigos ficam como estão e são sinalizados; a exclusividade vale para o que for gravado daqui em diante |
| Soma dos pagamentos igual ao total e "parcialmente pago" | Os dois só valem juntos se medirem coisas diferentes | A soma é do combinado; à parte, registra-se quanto já foi recebido |
| Desconto acima do limite "só com autorização" e sem usuários | Não há quem autorize | Com os usuários, pedidos depois: autoriza na hora quem tem a permissão, com o próprio usuário e senha, e a venda guarda o nome. Sem usuários cadastrados, o limite vale para todos |
| Não apagar movimentações e excluir produtos | O LabelStudio exclui de verdade | Com histórico, desativa; sem histórico, exclui |
| Devolução sempre gera entrada e peça avariada | Peça avariada não volta à venda | Entrada pela devolução e baixa por avaria, as duas registradas |
| Saldo inicial no cadastro e "nada de alteração silenciosa" | Digitar o saldo seria alterá-lo | O saldo inicial vira uma movimentação |

**Lacunas preenchidas**

| Faltava definir | Decisão |
| --- | --- |
| Compatibilidade com o LabelStudio 1.0.0 já instalado | Ele recusa, sem alterar, um banco mais novo. Os dois aplicativos saem juntos, na mesma versão e no mesmo instalador |
| Formato do código de barras interno | 10 números em CODE 128: curto para etiqueta de roupa e impossível de confundir com GTIN |
| Qual preço vai para a etiqueta em promoção | O de venda; o promocional é uma escolha explícita |
| Campo Marca, que o LabelStudio não tinha | Novo campo de etiqueta, desligado nos modelos existentes |
| Quantidades fracionadas | Até três casas para unidades de medida contínuas |
| Rateio e arredondamento | Centavos inteiros; o resto vai para os itens de maior valor |
| Confirmação repetida | Cada venda nasce com um identificador; gravar de novo não duplica |
| Onde ficam foto e logotipo | No banco, reduzidos, para entrarem na cópia de segurança |
| Cópia automática com o programa fechado | Roda na abertura seguinte; a tela diz isso |
| CNPJ com letras (desde julho de 2026) | Aceito e validado |
| Excluir dados de cliente com vendas (LGPD) | Anonimização |
| "Dia" e "mês" | Horário local; o banco guarda UTC |

**Reduzido de propósito:** fornecedores são texto com sugestões, não um cadastro; PostgreSQL e API não são implementados, só
preservados como possibilidade (identificadores globais, datas em UTC, SQL específico restrito à infraestrutura). O controle de
usuários, deixado de fora nesta análise, foi pedido depois da etapa 2 e está na seção 14 da especificação.

## 3. Arquitetura

```
LabelStudio.Desktop ───┐                        ┌─── StockManager.Desktop
   etiquetas           ├─► LabelStudio.Presentation ◄┤   produtos, estoque, vendas
                       │   tema, estilos, controles, │
                       │   diálogos, janela          │
                       ▼                             ▼
        Rendering · Barcode · Infrastructure (um DbContext, uma sequência de migrações)
                                   ▼
                              Application ─► Domain
```

Projetos novos: `LabelStudio.Presentation`, `StockManager.Desktop`, `StockManager.UnitTests`, `StockManager.IntegrationTests`.

### Modelo de dados

`Products` continua com os mesmos identificadores, porque rascunhos e histórico de impressão os guardam. Cada linha passa a pertencer a
uma família.

```
Categories 1─N Categories (subcategoria)
    1
    N
ProductFamilies 1─N Products 1─N StockMovements
    N                  1              N
    1                  N              1
Pictures           SaleItems N─1 Sales N─1 Customers
                       1          1─N SalePayments
                       N          1─N SaleReturns
                  SaleReturnItems N─1 SaleReturns

NumberSequences · BackupRecords · LabelRequests · ApplicationSettings
```

- Dinheiro em centavos e quantidades em milésimos, sempre inteiros: somas no banco são exatas.
- `Products.Stock` é um total mantido na mesma transação da movimentação e ignorado pelo EF em atualizações.
- Gatilhos do SQLite recusam alterar ou apagar movimentações.
- Índices exclusivos parciais para código e código de barras, sem os vazios e os repetidos herdados da 1.0.0.

### Pedido de etiqueta

```
StockManager                         banco                        LabelStudio
escolhe variações, quantidades ──► LabelRequests
sinaliza ou abre o programa ──────────────────────────────────► lê o pedido e o marca como atendido
                                   Products ◄───────────────────  consulta o cadastro atual
                                                                  preenche; o usuário escolhe modelo e imprime
```

O pedido passa pelo banco, e não por argumentos, porque assim funciona igual com o LabelStudio aberto ou fechado e é gravado em transação.

### Dois processos, um banco

- Arquivo `abertura.lock`: um processo por vez prepara o banco.
- Arquivo `em-uso.lock`: cada aplicativo o mantém aberto em modo compartilhado. Restaurar e atualizar exigem abri-lo em modo
  exclusivo, o que só dá certo com o outro fechado. O Windows libera a trava mesmo se o programa cair.
- O LabelStudio 1.0.0 não conhece essas travas; ele é percebido pelo identificador de instância única que já usa.

## 4. Mudanças no LabelStudio

Tudo o que muda nele, para poder ser conferido:

1. Controles, estilos, diálogos e janela passam para `LabelStudio.Presentation`, sem mudança visual.
2. Código e código de barras repetidos são recusados ao gravar; "Duplicar" deixa de repetir os códigos.
3. Produto com histórico é desativado em vez de excluído; desativados não aparecem nas listas.
4. Campo Marca no produto e na etiqueta.
5. Atende pedidos do StockManager e atualiza as listas quando o outro aplicativo altera dados.
6. Preferências gravadas por chave, banco sempre em WAL, abertura coordenada.
7. Depois que o StockManager cadastra usuários, o LabelStudio continua abrindo e imprimindo sem senha. Para produtos, cópias,
   restauração e pasta de dados, ele pede a autorização de alguém com a permissão. O nome da loja passa a ser alterado só no StockManager.

## 5. Etapas

| Etapa | Entrega | Conferência |
| --- | --- | --- |
| 1 | Esta análise | 601 testes de referência passando |
| 2 | Biblioteca visual comum, esquema novo, abertura coordenada, projeto StockManager | Testes do LabelStudio; atualização de um banco 1.0.0 |
| 3 | Produtos, variações, categorias, estoque, etiquetas; usuários e permissões (pedido depois da etapa 2) | Regras 1, 2, 5 e 11 do pedido; dois processos; funcionário sem permissão recusado no serviço e na tela |
| 4 | Clientes, vendas, pagamentos, devoluções, configurações | Regras 3, 4, 6 a 10, 12 a 14 |
| 5 | CSV, cópia e restauração | Regra 15 |
| 6 | Início e relatórios | Números conferidos contra as vendas de teste |
| 7 | Aceitação, instalador, documentação | Seção 17 da especificação |

**Andamento em 15/12/2026.** As sete etapas foram entregues. A compilação não tem avisos e todos os testes passam; as contagens
por projeto estão no fim desta seção.

- **Etapa 3, completa:** o LabelStudio atende o pedido de etiqueta. A etiqueta em edição passa a ter os produtos pedidos, como estão
  agora no cadastro, e o usuário escolhe o modelo, confere e imprime. Com uma janela aberta no LabelStudio, o pedido espera um clique
  em "Receber"; "Desfazer" volta à etiqueta anterior.
- **Etapa 4:**
  - telas de Clientes, com a ficha e o histórico, e de Vendas, com recebimento, devolução e cancelamento;
  - tela de Configurações, só para administradores;
  - testes de interface que percorrem os dois caminhos: cliente com desconto e pagamento dividido, e funcionário com autorização,
    devolução e cancelamento.
- **Etapa 5:**
  - tela Importar e exportar: modelos, associação das colunas, prévia linha a linha com erros e avisos, e gravação tudo ou nada;
    exportação dos cadastros e do estoque e, por período, de vendas, itens vendidos, pagamentos e movimentações;
  - tela Cópias de segurança: cópia manual conferida, agenda diária ou semanal com limite de cópias, histórico e restauração;
  - as cópias feitas pelo LabelStudio também passam a ser conferidas e a entrar no histórico;
  - defeito encontrado pelos testes e corrigido: em produto sem tamanho nem cor, o "Código do produto" vindo sem o código da variação
    era descartado sem aviso. Agora vale como o código da variação.
- **Etapa 6:**
  - tela Início, a primeira para todos, com estoque e cadastros e, para quem pode ver relatórios, as vendas do dia e do mês, o que
    falta receber e os mais vendidos;
  - tela Relatórios: doze relatórios, com período e categoria, gravados em planilha ou impressos pela janela do Windows com o
    logotipo da loja no cabeçalho;
  - o menu lateral rola quando não cabe na altura da janela, nos dois aplicativos.
- **Etapa 7:**
  - teste de aceitação (seção 17 da especificação), que percorre todo o caminho pelas telas:
    - cadastros, etiqueta impressa pelo LabelStudio no simulador e venda com desconto autorizado e pagamento dividido;
    - devolução, cancelamento, histórico, início e relatórios;
    - planilhas, cópia, restauração e reabertura com os dados intactos;
  - versão 1.1.0 com um instalador para os dois aplicativos, na mesma pasta, com os atalhos de cada um. O código de atualização é
    o mesmo da 1.0.0, que é substituída sem tocar nos dados;
  - o script de publicação roda os quatro projetos de teste e publica os dois aplicativos;
  - README, instalação, arquitetura e o [guia do StockManager](guia-do-usuario.md).
- **Testes ao fim da etapa 7:** 861, todos passando: 515 em `LabelStudio.UnitTests`, 105 em `LabelStudio.IntegrationTests`, 139 em
  `StockManager.UnitTests` e 102 em `StockManager.IntegrationTests`.

## 6. Riscos

| Risco | Tratamento |
| --- | --- |
| Migração em dados reais da 1.0.0 | Cópia automática antes; teste com banco gerado pela migração antiga, inclusive com códigos repetidos |
| Versões diferentes lado a lado | Instalador único; o mais antigo recusa abrir, sem alterar |
| Extração da biblioteca visual quebrar telas | Os testes abrem todas as telas e falham em qualquer vínculo ou recurso ausente |
| Recriação futura da tabela de movimentações perder os gatilhos | Teste que confere a existência deles |
| Usuários e senhas vistos como proteção dos dados | É controle de operação: quem acessa a conta do Windows acessa o banco. A especificação diz isso; senhas guardadas só como resumo, com espera crescente depois de erros |
| Funcionário bloqueado por uma permissão esquecida | Autorização na hora por quem tem a permissão, sem trocar de usuário |
