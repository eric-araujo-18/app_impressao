# Arquitetura

Para quem vai alterar ou revisar o código. O caminho da etiqueta até a impressora tem um documento próprio: [Motor de impressão e renderização](motor-de-impressao-e-renderizacao.md).

A solução tem dois aplicativos sobre as mesmas camadas e o mesmo banco: o LabelStudio, de etiquetas, e o StockManager, de produtos, estoque, clientes e registro de vendas. As decisões do StockManager estão em [análise e plano](stockmanager/analise-e-plano.md) e na [especificação](stockmanager/especificacao.md).

## Camadas

```mermaid
flowchart TB
    Desktop["LabelStudio.Desktop<br/>telas das etiquetas"]
    Store["StockManager.Desktop<br/>telas da loja"]
    Presentation["LabelStudio.Presentation<br/>componentes, estilos e diálogos comuns"]
    Infrastructure["LabelStudio.Infrastructure<br/>SQLite, registros e impressoras"]
    Rendering["LabelStudio.Rendering<br/>layout e desenho"]
    Barcode["LabelStudio.Barcode<br/>códigos de barras"]
    Application["LabelStudio.Application<br/>casos de uso e contratos"]
    Domain["LabelStudio.Domain<br/>regras da etiqueta e da loja"]
    Desktop --> Presentation & Rendering & Barcode
    Store --> Presentation
    Presentation --> Infrastructure
    Infrastructure & Rendering & Barcode --> Application
    Application --> Domain
```

| Projeto | Responsabilidade | Não pode conter |
| --- | --- | --- |
| `Domain` | Entidades da etiqueta e da loja, medidas, geometria das composições, limites, validações e as regras de venda, devolução e estoque | Referência a qualquer biblioteca externa |
| `Application` | Edição com desfazer, casos de uso, serviços, permissões, planilhas, relatórios e as interfaces que as outras camadas implementam | WPF, SkiaSharp, EF Core ou Win32 |
| `Barcode` | Codificação com ZXing.Net e conferência dos valores | Desenho |
| `Rendering` | Layout em pontos, desenho com SkiaSharp, PNG e PDF | Comandos de impressora |
| `Infrastructure` | Persistência, arquivos, registros, linguagens e conexões das impressoras | Regras de negócio |
| `Presentation` | Base visual dos dois aplicativos: estilos, temas, controles, diálogos, navegação, entrada com senha e autorização | Telas de um aplicativo só e regras de negócio |
| `Desktop` | Telas e view models do LabelStudio e a montagem dos serviços dele | Regras de negócio e acesso direto ao banco |
| `StockManager.Desktop` | Telas e view models do StockManager e a montagem dos serviços dele | Regras de negócio, acesso direto ao banco e impressão de etiquetas |

A montagem fica em [`DesktopServices.cs`](../src/LabelStudio.Desktop/DesktopServices.cs) e [`StoreServices.cs`](../src/StockManager.Desktop/StoreServices.cs), com Microsoft.Extensions.DependencyInjection. Cada projeto registra os próprios serviços em `DependencyInjection.cs`.

## Dois aplicativos, um banco

| Ponto | Como funciona |
| --- | --- |
| Cadastro de produtos | Um só. `ProductFamilies` guarda o produto e `Products` cada variação vendável, que é o que o LabelStudio sempre chamou de produto |
| Gravações ao mesmo tempo | Cada operação grava em uma transação que reserva o banco antes de ler (`BEGIN IMMEDIATE`, o padrão do Microsoft.Data.Sqlite). O outro aplicativo espera até 15 segundos, e nenhum saldo é calculado sobre um valor antigo |
| Mudanças feitas pelo outro | `DataChangeMonitor` percebe que o banco mudou; a janela recarrega as configurações, os usuários e a tela aberta |
| Pedido de etiquetas | O StockManager grava o pedido em `LabelRequests` e chama o LabelStudio que está na mesma pasta. O pedido vale por 15 minutos e é atendido uma vez só |
| Abertura | Só um aplicativo por vez confere, restaura e atualiza o banco (`abertura.lock`). Cada um marca que está usando a pasta (`em-uso.lock`), e a restauração espera os dois fecharem |
| Permissões | `AccessControl` guarda quem está conectado. Os serviços conferem a permissão antes de agir, e as telas só pedem a autorização de outra pessoa quando ela falta |
| Histórico | Gatilhos no banco recusam alterar ou apagar movimentações de estoque e apagar vendas |

## Edição

`LabelEditingSession` guarda a etiqueta em edição como um `LabelDocument` imutável. Cada mudança cria um documento novo, o que torna o desfazer simples e permite calcular o layout fora da linha de execução da tela. A tela só mostra a sessão e encaminha ações.

O componente de desenho está em `Controls/Designer`: uma parte pinta a cena, outra interpreta mouse e teclado, e outra cuida das réguas e guias. As regras de mover, redimensionar e encaixar ficam em `Domain/Services` e são testadas sem interface.

## Impressão

`IPrinterService` é o único ponto que as telas conhecem. Por dentro, ele combina três peças independentes:

| Peça | Interface | Implementações |
| --- | --- | --- |
| Modelo: limites, opções e utilitários | `IPrinterModel` | Elgin L42 Pro Full, Windows, ZPL, EPL2, PPLB e PPLA genéricas |
| Linguagem | `INativeLabelGenerator` | ZPL, EPL2, PPLB e PPLA |
| Conexão | `IPrintTransport` | Fila do Windows, rede e serial |

O driver do Windows (`IWindowsDriverPrinter`) e o simulador (`IPrintSimulator`) completam as saídas.

### Incluir uma impressora

1. Crie uma classe que implemente `IPrinterModel`. Use [`ElginL42ProFull.cs`](../src/LabelStudio.Infrastructure/Printers/Elgin/ElginL42ProFull.cs) como referência.
2. Preencha o `PrinterProfile` com os dados do manual: linguagens e nível de evidência, resoluções com largura útil, velocidades, densidade e limites de altura. Deixe vazio o que não souber; a tela esconde a opção.
3. Em `DriverNameHints`, coloque trechos do nome do driver, para que ela seja reconhecida no Windows.
4. Em `GetUtilityCommand`, devolva apenas comandos documentados. Para o resto, devolva nulo e descreva os passos em `GetManualInstructions`.
5. Registre a classe em `DependencyInjection.AddPrinting`.
6. Inclua testes como os de `ElginProfileTests`.

Nenhuma tela precisa mudar. Para uma linguagem nova, veja [Incluir uma linguagem](motor-de-impressao-e-renderizacao.md#incluir-uma-linguagem).

## Dados

O banco SQLite é criado e atualizado por migrations do EF Core quando o programa abre.

| Tabela | Conteúdo |
| --- | --- |
| `ProductFamilies` e `Products` | Produtos e suas variações, com saldo, custo e uma coluna de pesquisa sem acentos |
| `Categories` | Categorias e subcategorias |
| `StockMovements` | Cada entrada, saída, venda, devolução e ajuste, com o saldo depois dele; nunca alterada nem apagada |
| `Sales`, `SaleItems`, `SalePayments`, `SaleReturns` e `SaleReturnItems` | Vendas, itens, formas de pagamento informadas e devoluções. Nenhum dado de cartão |
| `Customers` | Clientes; ao apagar um com compras, só os dados pessoais saem |
| `UserAccounts` | Usuários, com a senha guardada só como resumo PBKDF2 |
| `LabelRequests` e `LabelRequestItems` | Pedido de etiquetas à espera do LabelStudio |
| `BackupRecords` | Histórico das cópias de segurança |
| `Pictures` | Fotos dos produtos e o logotipo da loja |
| `NumberSequences` | Numeração das vendas e dos códigos internos |
| `LabelTemplates` e `LabelElements` | Modelos e seus elementos, excluídos em conjunto |
| `PrinterConfigurations` | Impressoras, com conexão, linguagem, papel e calibração |
| `PrintHistory` | Envios: data, impressora, modelo, produtos, quantidade, ajustes, resultado e uma cópia da etiqueta |
| `ApplicationSettings` | Preferências, em pares de chave e valor |

Conteúdo da pasta de dados:

| Arquivo ou pasta | Conteúdo |
| --- | --- |
| `labelstudio.db` | Banco de dados |
| `rascunho.json` | Etiqueta em edição, para continuar de onde parou |
| `logs` | Registros diários; são mantidos os 30 mais recentes |
| `Simulações` | Resultado do simulador |
| `Cópias de segurança` | Cópias feitas pelo usuário e as automáticas |
| `pasta-de-dados.txt` | Só na pasta padrão, quando os dados foram movidos: aponta o novo lugar |
| `abertura.lock` e `em-uso.lock` | Coordenação entre os dois aplicativos; sem conteúdo |
| `restaurar-ao-abrir.lsbackup` | Cópia escolhida para restaurar, aplicada na próxima abertura |

Proteções na abertura:

- Antes de uma migration, o banco é copiado.
- Um banco danificado é renomeado e preservado, e o programa abre com um novo.
- Um banco gravado por uma versão mais nova não é alterado; o programa pede a atualização.
- Cada aplicativo abre uma vez por pasta de dados; os dois podem usá-la ao mesmo tempo.

### Mudar o banco

```powershell
dotnet tool restore
dotnet ef migrations add NomeDaMudanca --project src/LabelStudio.Infrastructure --output-dir Persistence/Migrations
```

O teste `Migracoes_cobrem_todo_o_modelo` falha quando o modelo muda e a migration é esquecida. Há cinco migrations: `Inicial`, da versão 1.0.0; `StockManager`, da 1.1.0, que converte cada produto antigo em um produto de uma variação, com os mesmos identificadores; `Atacado`, que acrescenta o preço de atacado e a quantidade a partir da qual ele vale, a marca de atacado nos itens vendidos, o número da nota fiscal nas movimentações e as opções de preço dos pedidos de etiqueta; e `CaixaECarne`, da 1.2.0, que acrescenta o número da parcela nos pagamentos, os recebimentos de parcelas, os caixas e os lançamentos do caixa, com gatilhos que impedem apagá-los e um índice único sobre uma coluna calculada que deixa um só caixa aberto; e `FornecedoresEContasAPagar`, da 1.3.0, que acrescenta os fornecedores, as contas a pagar e os pagamentos delas, com gatilhos que impedem apagar contas e pagamentos, e liga os produtos e as entradas de mercadoria ao fornecedor e ao custo da compra. As colunas novas das tabelas antigas não têm chave estrangeira: com ela, o SQLite recriaria essas tabelas, o que apagaria os gatilhos delas e reiniciaria a numeração. Os fornecedores já digitados nos produtos viram cadastros na primeira abertura. `UpgradeTests` abre um banco gravado como a 1.0.0 o deixaria e confere que os produtos antigos chegam sem atacado. A cada migration nova, inclua um teste como esse.

## Erros e registros

Validações devolvem `ValidationIssue`, com código, gravidade e texto para o usuário. Falhas inesperadas passam por um único lugar, que mostra uma mensagem simples e grava os detalhes em `logs`. Nada é enviado pela internet. Os registros trazem eventos, nomes de impressoras, caminhos de arquivos e detalhes de erros.

## Testes

| Projeto | O que cobre |
| --- | --- |
| `LabelStudio.UnitTests` | Medidas, composições, validações, edição, layout, códigos de barras e comandos, com impressoras virtuais que interpretam ZPL e EPL2 |
| `LabelStudio.IntegrationTests` | Banco, cópia e restauração, envio por rede e pelo spooler, e as telas reais em uma área de trabalho invisível |
| `StockManager.UnitTests` | Regras da loja sem banco: valores e descontos, vendas e devoluções, cadastros, permissões e planilhas |
| `StockManager.IntegrationTests` | Banco em disco, os dois aplicativos ao mesmo tempo, permissões nos serviços, relatórios, cópias e as telas reais do StockManager |

Os testes de interface falham se houver erro de vinculação, recurso ausente, controle sem nome para leitores de tela ou aviso de falha inesperada, aquele que o aplicativo mostra quando uma exceção escapa; nesse caso, o teste traz o registro do aplicativo na mensagem. O teste de aceitação (`AcceptanceTests`) percorre o caminho completo da loja pelas telas: cadastros, etiquetas impressas pelo LabelStudio no simulador, venda, devolução, cancelamento, relatórios, planilhas, cópia, restauração e reabertura.

Nenhum teste imprime em impressora de verdade: os de etiqueta escolhem o simulador ou gravam em arquivo, e os de relatório trocam a janela de impressão do Windows por uma que só guarda o documento.

## Decisões

| Decisão | Motivo |
| --- | --- |
| Layout em pontos inteiros, e não em milímetros com arredondamento no fim | A tela mostra o que a cabeça consegue imprimir |
| Textos como imagem e barras como comando | Fidelidade ao desenho sem perder a precisão das barras |
| Driver do Windows usado por GDI, com a imagem já na resolução dele | Nenhuma redução ou ampliação fica a cargo do driver |
| Fila do Windows acompanhada depois do envio | Diferenciar o que saiu da fila, o que está parado e o que falhou |
| Executável único e autocontido, sem compactação | Abre mais rápido; em troca, o arquivo é maior |
| Instalador por usuário | Não exige senha de administrador |
| Um instalador para os dois aplicativos | Ficam sempre na mesma versão e na mesma pasta, que é onde um encontra o outro. O `UpgradeCode` continua o da 1.0.0 |
| Um banco para os dois aplicativos, no próprio computador | Um só cadastro de produtos, sem sincronização. O SQLite não é um servidor: pastas de rede são recusadas |
| Permissões conferidas nos serviços, e não só nas telas | Uma tela que esqueça de pedir autorização não abre uma brecha |
| Relatórios e comprovantes impressos pela janela do Windows | São documentos de página ou de bobina; o motor de etiquetas continua só para etiquetas |
| Barra de módulos no StockManager e navegação lateral no LabelStudio | O StockManager segue o sistema em planilha que a loja já usava. A casca (`ShellViewModelBase`) é a mesma; só o desenho muda, conforme `UsesModules` |
| Produtos em lista e formulário na mesma tela | É como a loja já trabalhava. O formulário (`ProductFormViewModel`) grava pelo mesmo `CatalogService` do cadastro completo e recusa gravar por cima de um produto alterado em outro lugar |
| Pagamentos só registrados | Não há integração com bancos, maquininhas ou gateways, e nenhum dado de cartão é guardado |
| WiX 5 no instalador | A partir da versão 6, o projeto [pede uma taxa de manutenção](https://docs.firegiant.com/wix/osmf/) a quem usa os binários para gerar receita. Em troca, as correções de segurança da versão 5 [terminaram em fevereiro de 2026](https://docs.firegiant.com/wix/). Ela só é usada para gerar o MSI e não vai para o computador do usuário. |
| Biblioteca E1 Etiqueta da Elgin não incluída | É proprietária; ZPL pela fila do Windows ou pela rede cobre o mesmo uso |
