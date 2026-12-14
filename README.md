# LabelStudio

Aplicativo para Windows que cria e imprime etiquetas comerciais: preço, roupas, promoções, código de barras e identificação de produtos. Foi feito com atenção especial à impressora térmica **Elgin L42 Pro Full** e funciona sem internet, sem cadastro e sem assinatura.

![Editor do LabelStudio, com os dados da etiqueta à esquerda e o desenho em tamanho real à direita](docs/imagens/editor.png)

- [O que ele faz](#o-que-ele-faz)
- [Instalar e usar](#instalar-e-usar)
- [Configurar a Elgin L42 Pro Full](#configurar-a-elgin-l42-pro-full)
- [Outras impressoras](#outras-impressoras)
- [Solução de problemas](#solução-de-problemas)
- [Executar a partir do código](#executar-a-partir-do-código)
- [Arquitetura](#arquitetura)
- [Limitações conhecidas](#limitações-conhecidas)
- [Como contribuir](#como-contribuir)
- [Licença](#licença)

## O que ele faz

**Cria etiquetas sob medida.** Nome da loja, produto, código, preço, tamanho, cor e código de barras são opcionais e ligados um a um. Textos livres, linhas e molduras completam o desenho. Cada elemento pode ser arrastado, redimensionado, alinhado e distribuído, sempre dentro dos limites da etiqueta. As medidas são em milímetros (ou em centímetros e polegadas, se você preferir).

**Imprime uma, duas ou três por vez.** Lado a lado ou uma abaixo da outra, iguais ou com produtos diferentes. Antes de enviar, o programa confere se a composição cabe na largura da impressora e, se não couber, informa quantas cabem.

**Mostra o resultado exato.** A visualização de impressão é a própria imagem que vai para a impressora, ponto por ponto, na resolução da cabeça. Ela pode ser salva como imagem, PDF ou arquivo de comandos.

![Visualização de impressão com três etiquetas lado a lado](docs/imagens/visualizacao.png)

**Gera códigos de barras legíveis.** EAN‑13, EAN‑8, UPC‑A, CODE 128 e CODE 39, com conferência dos dígitos. As barras ocupam sempre um número inteiro de pontos, e o programa avisa quando o código ficaria pequeno demais para um leitor comum.

**Guarda o seu trabalho.** Cadastro de produtos com pesquisa, modelos que podem ser duplicados e levados para outro computador, histórico de impressão e rascunho recuperado quando o programa é reaberto.

**Diz a verdade sobre a impressão.** O histórico separa "Na fila do Windows", "Enviada pelo Windows", "Enviada à impressora", "Recebida sem erros", "Simulação" e "Falhou". Enviar os dados não prova que a etiqueta saiu no papel, e o programa não afirma isso.

**Funciona sem impressora.** O simulador percorre todas as etapas e grava a imagem e os comandos em uma pasta, sempre identificado como simulação.

| Início | Impressoras | Tema escuro |
| --- | --- | --- |
| ![Tela inicial](docs/imagens/inicio.png) | ![Tela de impressoras](docs/imagens/impressoras.png) | ![Editor no tema escuro](docs/imagens/escuro.png) |

## Instalar e usar

É preciso ter Windows 10 ou 11 de 64 bits. Não é necessário instalar o .NET.

1. Baixe um dos arquivos da [versão mais recente](https://github.com/eric-araujo-18/app_impressao/releases/latest), ou [gere-os a partir do código](#gerar-o-executável-e-o-instalador):
   - `LabelStudio-x.y.z-win-x64.msi` é o instalador. Ele cria os atalhos e não pede senha de administrador.
   - `LabelStudio-x.y.z-win-x64.zip` é a versão sem instalação. Extraia a pasta e abra `LabelStudio.exe`.
2. Se aparecer "O Windows protegeu o computador", clique em **Mais informações** e em **Executar assim mesmo**. O aviso existe porque o programa ainda não tem assinatura digital; confira antes se o arquivo veio da página oficial do projeto.

Para criar a primeira etiqueta:

1. Abra **Modelos salvos** e escolha um dos cinco exemplos, ou clique em **Nova etiqueta**.
2. Na aba **Dados**, digite as informações ou clique em **Escolher produtos…**.
3. Na aba **Etiqueta**, informe o tamanho do rolo e se sairão 1, 2 ou 3 etiquetas por vez.
4. Clique em **Visualizar impressão** para conferir e em **Imprimir**.

Os dados ficam em `%LOCALAPPDATA%\LabelStudio`, fora da pasta do programa, e por isso são mantidos nas atualizações. Atualização, cópia de segurança, mudança de pasta e desinstalação estão em [Instalação e atualização](docs/instalacao-e-atualizacao.md). Pressione <kbd>F1</kbd> no programa para ver os atalhos de teclado.

## Configurar a Elgin L42 Pro Full

1. Instale o driver fornecido pela Elgin e confira se a impressora aparece no Windows.
2. Abra o LabelStudio. Na primeira vez, ele reconhece a impressora e a deixa selecionada. Se ela foi instalada depois, use **Impressoras › Adicionar impressora**.
3. Coloque o rolo, com a guia encostada no papel, e clique em **Calibrar o sensor**. Também é possível calibrar no painel: segure FEED e solte depois de duas piscadas verdes.
4. Clique em **Imprimir teste…** e confira a etiqueta.
5. Se a impressão sair deslocada, abra **Calibração da posição**. O assistente calcula a correção a partir de duas medidas com a régua.

A linguagem recomendada é a ZPL, a mesma que o driver oficial da Elgin para Linux envia a este modelo. A impressora também pode ser ligada direto pela rede (porta 9100) ou pela serial, sem driver. O programa já conhece os limites do equipamento: 108 mm de largura de impressão a 203 dpi, 106 mm com a cabeça opcional de 300 dpi, velocidade de 2 a 4 pol./s e densidade de 0 a 30.

A origem de cada comando, o que é documentado pela Elgin e o que ainda precisa ser confirmado no equipamento estão em [Elgin L42 Pro Full](docs/elgin-l42-pro-full.md).

## Outras impressoras

| Se a sua impressora… | Escolha o modelo |
| --- | --- |
| tem driver instalado no Windows, de qualquer tipo | Impressora do Windows |
| entende ZPL, EPL2, PPLA ou PPLB | O modelo genérico da linguagem, informando a largura útil do manual |
| ainda não chegou | Simulador |

Para incluir um modelo com recursos próprios, implemente `IPrinterModel` e registre a classe. O editor e as telas não mudam. O passo a passo está em [Arquitetura](docs/arquitetura.md#incluir-uma-impressora).

## Solução de problemas

| O que acontece | O que fazer |
| --- | --- |
| Saem letras e símbolos soltos no lugar da etiqueta | A impressora não reconheceu a linguagem. Firmwares antigos da L42 Pro podem não ter ZPL: escolha EPL2 ou o driver do Windows, ou atualize o firmware com o utilitário da Elgin. |
| As etiquetas saem em branco | Confira o método. Sem ribbon, o papel precisa ser térmico e o método, **Térmica direta**. Com ribbon, use **Transferência térmica**. |
| A posição muda a cada etiqueta | Calibre o sensor e confira se o tamanho informado no editor é o do rolo. |
| A impressão sai sempre deslocada | Use o assistente de **Calibração da posição**. |
| A impressão sai clara | Aumente a densidade aos poucos e limpe a cabeça com álcool isopropílico, com a impressora desligada e fria. |
| "Não cabe na largura da impressora" | Diminua a etiqueta, a quantidade lado a lado ou o espaço entre elas. Três etiquetas de 40 mm, por exemplo, não cabem em 108 mm. |
| O leitor não lê o código de barras | Aumente a largura do código. O editor avisa quando a barra mais fina fica abaixo do recomendado. |
| A impressora não aparece | Instale o driver, confira se ela aparece no Windows e clique em **Atualizar lista**. |
| O histórico mostra "Na fila do Windows" | A impressora está desligada, sem papel ou em pausa. O trabalho sai quando ela voltar. |

Se o problema continuar, use **Configurações › Abrir registros**. Os arquivos ficam só no seu computador. O guia de botões e luzes da Elgin está em **Impressoras › Guia da impressora**.

## Executar a partir do código

É preciso ter o [SDK do .NET 10](https://dotnet.microsoft.com/download/dotnet/10.0) no Windows. O Visual Studio 2026 é a IDE recomendada, com a carga de trabalho de desenvolvimento para desktop com .NET, mas não é obrigatório.

```powershell
git clone https://github.com/eric-araujo-18/app_impressao.git LabelStudio
cd LabelStudio
dotnet restore
dotnet build
dotnet run --project src/LabelStudio.Desktop
```

O banco de dados é criado na primeira execução. Para experimentar sem tocar nos seus dados, aponte o programa para outra pasta:

```powershell
$env:LABELSTUDIO_DATA = "$env:TEMP\labelstudio-teste"
dotnet run --project src/LabelStudio.Desktop
```

### Testes

```powershell
dotnet test --project tests/LabelStudio.UnitTests
dotnet test --project tests/LabelStudio.IntegrationTests
```

Os testes não enviam nada às suas impressoras. Os de interface abrem o programa em uma área de trabalho invisível do Windows, com uma pasta de dados própria, e os do spooler gravam em arquivo.

### Gerar o executável e o instalador

```powershell
powershell -ExecutionPolicy Bypass -File scripts/publicar.ps1
```

O script executa os testes e cria em `artifacts` o programa autocontido, o ZIP, o instalador MSI e as somas SHA‑256. As opções estão em [Instalação e atualização](docs/instalacao-e-atualizacao.md#para-quem-distribui-gerar-uma-versão).

## Arquitetura

C# e .NET 10, WPF com MVVM (CommunityToolkit.Mvvm), SQLite com EF Core 10, SkiaSharp para o desenho, ZXing.Net para os códigos de barras, xUnit nos testes e WiX no instalador.

```text
LabelStudio.sln
├── src
│   ├── LabelStudio.Domain          Etiqueta, medidas, limites e validações. Não depende de nada.
│   ├── LabelStudio.Application     Casos de uso, edição com desfazer e contratos de impressão e gravação
│   ├── LabelStudio.Barcode         Codificação e conferência dos códigos de barras
│   ├── LabelStudio.Rendering       Motor de layout e desenho em pontos da impressora
│   ├── LabelStudio.Infrastructure  Banco de dados, registros e impressoras (ZPL, EPL2, PPLB, PPLA, driver)
│   └── LabelStudio.Desktop         Telas, componentes visuais e temas
├── tests
│   ├── LabelStudio.UnitTests
│   └── LabelStudio.IntegrationTests
├── installer                       Instalador MSI
├── scripts                         Geração da versão para distribuição
└── docs                            Guias, exemplos e imagens
```

| Documento | Conteúdo |
| --- | --- |
| [Arquitetura](docs/arquitetura.md) | Camadas, decisões, banco de dados e como incluir uma impressora |
| [Motor de impressão e renderização](docs/motor-de-impressao-e-renderizacao.md) | De milímetros a comandos: como a visualização e o papel usam a mesma definição |
| [Elgin L42 Pro Full](docs/elgin-l42-pro-full.md) | Capacidades, origem de cada comando e grau de confirmação |
| [Plano de teste físico](docs/plano-de-teste-fisico.md) | Roteiro para homologar a impressão com o equipamento |
| [Instalação e atualização](docs/instalacao-e-atualizacao.md) | Instalar, atualizar, copiar os dados, desinstalar e distribuir |
| [Exemplos](docs/exemplos/README.md) | Modelos para importar, configurações de impressora e comandos gerados |

## Limitações conhecidas

- **Ainda não houve teste em uma impressora física.** Os comandos foram conferidos com a documentação e por interpretadores que redesenham a etiqueta a partir dos dados enviados. Antes do uso em produção, siga o [plano de teste físico](docs/plano-de-teste-fisico.md).
- EPL2 e PPLB seguem a referência dessas linguagens, que a Elgin declara emular. Confirme com uma etiqueta de teste.
- PPLA usa apenas as fontes internas da impressora: o texto sai sem negrito, sem giro e sem as fontes do Windows.
- Pelo Windows, o programa sabe quando o trabalho saiu da fila, mas não se ele foi impresso. A consulta de situação existe na conexão por rede e serial.
- O executável não tem assinatura digital, por isso o Windows mostra um aviso na primeira abertura.

## Como contribuir

1. Abra uma issue com o problema ou a ideia. Para falhas de impressão, informe o modelo, o firmware, se souber, a linguagem e, se puder, o arquivo de comandos salvo na visualização.
2. Crie um ramo, faça a mudança e inclua testes. Regras de negócio ficam em `Domain` ou `Application`, nunca nas telas.
3. Rode os dois projetos de teste antes de abrir o pull request.

Comandos de impressora só entram com a fonte indicada: documento do fabricante, driver oficial ou referência da linguagem. Não inclua bancos de dados, cópias de segurança, credenciais nem dados reais de clientes.

## Licença

[MIT](LICENSE). As bibliotecas usadas e suas licenças estão em [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

O LabelStudio é um projeto independente, sem vínculo com a Elgin ou com a Zebra. As marcas citadas pertencem aos seus donos.
