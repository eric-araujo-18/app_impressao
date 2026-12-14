# Arquitetura

Para quem vai alterar ou revisar o código. O caminho da etiqueta até a impressora tem um documento próprio: [Motor de impressão e renderização](motor-de-impressao-e-renderizacao.md).

## Camadas

```mermaid
flowchart TB
    Desktop["LabelStudio.Desktop<br/>telas, componentes e temas"]
    Infrastructure["LabelStudio.Infrastructure<br/>SQLite, registros e impressoras"]
    Rendering["LabelStudio.Rendering<br/>layout e desenho"]
    Barcode["LabelStudio.Barcode<br/>códigos de barras"]
    Application["LabelStudio.Application<br/>casos de uso e contratos"]
    Domain["LabelStudio.Domain<br/>regras da etiqueta"]
    Desktop --> Infrastructure & Rendering & Barcode
    Infrastructure & Rendering & Barcode --> Application
    Application --> Domain
```

| Projeto | Responsabilidade | Não pode conter |
| --- | --- | --- |
| `Domain` | Entidades, medidas, geometria das composições, limites e validações | Referência a qualquer biblioteca externa |
| `Application` | Edição com desfazer, casos de uso, serviços e as interfaces que as outras camadas implementam | WPF, SkiaSharp, EF Core ou Win32 |
| `Barcode` | Codificação com ZXing.Net e conferência dos valores | Desenho |
| `Rendering` | Layout em pontos, desenho com SkiaSharp, PNG e PDF | Comandos de impressora |
| `Infrastructure` | Persistência, arquivos, registros, linguagens e conexões das impressoras | Regras de negócio |
| `Desktop` | Telas, view models, componentes visuais e a montagem dos serviços | Regras de negócio e acesso direto ao banco |

A montagem fica em [`DesktopServices.cs`](../src/LabelStudio.Desktop/DesktopServices.cs), com Microsoft.Extensions.DependencyInjection. Cada projeto registra os próprios serviços em `DependencyInjection.cs`.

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
| `Products` | Cadastro de produtos, com uma coluna de pesquisa sem acentos |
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

Proteções na abertura:

- Antes de uma migration, o banco é copiado.
- Um banco danificado é renomeado e preservado, e o programa abre com um novo.
- Um banco gravado por uma versão mais nova não é alterado; o programa pede a atualização.
- Só uma instância usa cada pasta de dados.

### Mudar o banco

```powershell
dotnet tool restore
dotnet ef migrations add NomeDaMudanca --project src/LabelStudio.Infrastructure --output-dir Persistence/Migrations
```

O teste `Migracoes_cobrem_todo_o_modelo` falha quando o modelo muda e a migration é esquecida. Hoje existe só a migration inicial. Ao criar a segunda, inclua um teste que abra um banco da versão anterior.

## Erros e registros

Validações devolvem `ValidationIssue`, com código, gravidade e texto para o usuário. Falhas inesperadas passam por um único lugar, que mostra uma mensagem simples e grava os detalhes em `logs`. Nada é enviado pela internet. Os registros trazem eventos, nomes de impressoras, caminhos de arquivos e detalhes de erros.

## Testes

| Projeto | O que cobre |
| --- | --- |
| `LabelStudio.UnitTests` | Medidas, composições, validações, edição, layout, códigos de barras e comandos, com impressoras virtuais que interpretam ZPL e EPL2 |
| `LabelStudio.IntegrationTests` | Banco, cópia e restauração, envio por rede e pelo spooler, e as telas reais em uma área de trabalho invisível |

Os testes de interface falham se houver erro de vinculação, recurso ausente ou controle sem nome para leitores de tela.

## Decisões

| Decisão | Motivo |
| --- | --- |
| Layout em pontos inteiros, e não em milímetros com arredondamento no fim | A tela mostra o que a cabeça consegue imprimir |
| Textos como imagem e barras como comando | Fidelidade ao desenho sem perder a precisão das barras |
| Driver do Windows usado por GDI, com a imagem já na resolução dele | Nenhuma redução ou ampliação fica a cargo do driver |
| Fila do Windows acompanhada depois do envio | Diferenciar o que saiu da fila, o que está parado e o que falhou |
| Executável único e autocontido, sem compactação | Abre mais rápido; em troca, o arquivo é maior |
| Instalador por usuário | Não exige senha de administrador |
| WiX 5 no instalador | A partir da versão 6, o projeto [pede uma taxa de manutenção](https://docs.firegiant.com/wix/osmf/) a quem usa os binários para gerar receita. Em troca, as correções de segurança da versão 5 [terminaram em fevereiro de 2026](https://docs.firegiant.com/wix/). Ela só é usada para gerar o MSI e não vai para o computador do usuário. |
| Biblioteca E1 Etiqueta da Elgin não incluída | É proprietária; ZPL pela fila do Windows ou pela rede cobre o mesmo uso |
