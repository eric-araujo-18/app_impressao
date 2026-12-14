# Motor de impressão e renderização

Este documento explica como uma etiqueta definida em milímetros vira pontos na tela e no papel, e por que os dois resultados coincidem. Serve para quem vai alterar o desenho, incluir uma linguagem de impressora ou investigar uma diferença entre a tela e o papel.

## Visão geral

Há uma única definição da etiqueta, `LabelDocument`, e um único lugar que decide onde cada coisa fica, o motor de layout. Tudo o que vem depois só desenha ou traduz posições já decididas.

```mermaid
flowchart LR
    D["LabelDocument<br/>medidas em mm"] --> L["LabelLayoutEngine<br/>posições em pontos inteiros"]
    L --> S["LabelScene<br/>páginas e itens"]
    S --> E["ScenePainter<br/>editor e PDF"]
    S --> R["LabelRasterizer<br/>imagem de 1 bit"]
    R --> V["Visualização, PNG<br/>e driver do Windows"]
    S --> G["Geradores nativos<br/>ZPL, EPL2, PPLB, PPLA"]
    R --> G
    G --> T["Fila do Windows,<br/>rede, serial ou simulador"]
```

| Etapa | Tipo principal | Projeto |
| --- | --- | --- |
| Definição | `LabelDocument`, `LabelElement`, `CompositionSettings` | Domain |
| Composição no papel | `CompositionGeometry` | Domain |
| Layout | `LabelLayoutEngine`, `ElementLayouter`, `TextComponent`, `BarcodeComponent` | Rendering |
| Cena | `LabelScene`, `ScenePage`, `SceneItem` | Application |
| Desenho | `ScenePainter`, `LabelRasterizer` | Rendering |
| Comandos | `INativeLabelGenerator`, `SceneDecomposer` | Infrastructure |
| Envio | `IPrintTransport`, `IWindowsDriverPrinter`, `IPrintSimulator` | Infrastructure |
| Coordenação | `PrinterService`, `PrintPlan` | Application |

## De milímetros a pontos

`pontos = milímetros × dpi ÷ 25,4`, com arredondamento para o inteiro mais próximo. A 203 dpi um ponto mede cerca de 0,125 mm; a 300 dpi, cerca de 0,085 mm.

As duas bordas de cada elemento são arredondadas separadamente, e não a posição e a largura. Assim, elementos encostados no editor continuam encostados no papel.

O layout é calculado na resolução da impressora selecionada. Por isso o editor já mostra o efeito do arredondamento, e trocar a impressora refaz o cálculo. Um driver do Windows com mais de 1200 dpi usa uma fração inteira da resolução, para que a imagem não fique grande demais.

## Composição: uma, duas ou três etiquetas

`CompositionGeometry` posiciona as etiquetas em milímetros e devolve os **formulários**, que são os trechos de papel enviados de cada vez.

| Disposição | Formulário |
| --- | --- |
| Lado a lado | Um formulário com a linha inteira: borda do rolo + larguras + espaços |
| Uma abaixo da outra, em adesivos separados | Um formulário por etiqueta, para a impressora se alinhar em cada intervalo |
| Uma abaixo da outra, no mesmo adesivo ou tag | Um formulário com todas |

Com produtos diferentes, as posições são preenchidas na ordem. Sete produtos em grupos de três geram três composições, e a última fica com duas posições em branco. `PrintSequencer` agrupa páginas iguais para usar o contador de cópias da própria impressora.

`PrintCompatibilityValidator` compara o resultado com os limites do modelo: largura útil, altura mínima e máxima e faixa do Peel Off. Um problema classificado como erro bloqueia o envio.

## Texto

- As fontes são as instaladas no Windows. Se a escolhida não existir no computador, outra é usada e o editor avisa. Caracteres ausentes na fonte são buscados em outra fonte do sistema.
- O contorno das letras é extraído uma vez, em tamanho grande, e escalado na hora de desenhar, sem ajustes que dependam do tamanho. A quebra de linha é, portanto, a mesma em qualquer zoom e resolução.
- Um texto que não cabe quebra em linhas e, se a opção estiver ligada, diminui de 0,25 em 0,25 pt. Se ainda assim não couber, é cortado com reticências. Redução e corte geram aviso.
- Na imagem de 1 bit, um ponto é preto quando a cobertura passa da metade. Texto girado é desenhado na horizontal e depois girado ponto a ponto, para que as letras fiquem idênticas.

## Códigos de barras

A codificação é feita pela ZXing.Net, no projeto `LabelStudio.Barcode`. O motor usa apenas a sequência de barras e espaços e a desenha em pontos inteiros; nenhuma imagem é redimensionada.

| Regra | Limite |
| --- | --- |
| Barra mais fina: erro | Menor que 0,165 mm |
| Barra mais fina: aviso | Menor que 0,245 mm |
| Barra mais fina: maior valor automático | 0,5 mm |
| Altura das barras: erro | Menor que 2 mm |
| Altura das barras: aviso | Menor que 5 mm |

Na opção "A maior que couber", o programa escolhe o maior número inteiro de pontos por módulo que cabe no elemento, já com as margens claras exigidas pela simbologia. Nada pode ser desenhado sobre o código sem que um aviso apareça.

No formato automático, um valor que é um EAN‑13 válido vira EAN‑13, e qualquer outro vira CODE 128.

## Comandos nativos

`SceneDecomposer` separa cada página em três grupos:

1. **Códigos de barras isolados** usam o comando da impressora, com a posição e a largura de módulo já calculadas.
2. **Linhas e molduras isoladas** viram comandos de retângulo.
3. **Todo o resto vira imagem de 1 bit** na resolução da cabeça, recortada na área com tinta: textos, os números dos códigos e elementos sobrepostos.

Essa divisão existe porque as fontes internas da impressora não são as da tela, enquanto barras e retângulos são exatos em qualquer equipamento. Itens sobrepostos vão sempre como imagem, porque nos comandos nativos a ordem de desenho se perde. Um código só usa o comando nativo quando a linguagem consegue reproduzir exatamente a mesma sequência de barras. A opção **Envio** da impressora também permite mandar a etiqueta inteira como imagem.

PPLA é a exceção: usa as fontes internas e, por isso, o texto difere do mostrado. O programa avisa antes de imprimir.

Pela serial, as imagens em ZPL seguem em hexadecimal, porque dados binários poderiam conter os caracteres do controle de fluxo XON/XOFF.

## O mesmo objeto do começo ao fim

`IPrinterService.CreatePlan` valida o documento e devolve um `PrintPlan`, com a cena já posicionada e calibrada. A janela de visualização mostra esse plano, e `PrintAsync` envia **o mesmo objeto**. Não há um segundo cálculo entre conferir e imprimir.

Na conexão pelo driver do Windows, cada página é enviada como a imagem de 1 bit na resolução do driver. A escala não é deixada para ele.

## Calibração

A calibração de posição é um deslocamento em milímetros, somado às coordenadas na criação do plano. Não altera configurações gravadas na impressora nem o documento. Se o deslocamento empurrar algo para fora do papel, aparece o aviso `print.clipped`.

Na etiqueta de teste, a moldura fica a 2 mm de cada borda. O assistente pede as distâncias medidas à esquerda (A) e em cima (B) e calcula `nova = atual + 2 − medida`. Uma régua impressa de 20 mm confere a escala.

## Resultado do envio

| Conexão | O que é possível saber | Texto no histórico |
| --- | --- | --- |
| Fila do Windows | O trabalho saiu da fila sem erro registrado | Enviada pelo Windows |
| Fila do Windows | O trabalho continua na fila depois de alguns segundos | Na fila do Windows |
| Rede ou serial | Todos os dados foram aceitos pela conexão | Enviada à impressora |
| Rede ou serial, com a consulta ligada | A impressora respondeu que não há erro | Recebida sem erros |
| Simulador | Os arquivos foram gravados | Simulação |
| Qualquer uma | Houve erro | Falhou |

Nenhum desses textos afirma que a etiqueta saiu no papel. Se a fila do Windows apagar o trabalho por erro, o programa consulta o registro de eventos do próprio Windows para não tratar a falha como sucesso.

## Simulação

O simulador executa o mesmo caminho e troca apenas o envio. Cada simulação cria uma pasta em `Simulações`, dentro da pasta de dados:

| Arquivo | Conteúdo |
| --- | --- |
| `etiqueta-001.png`, … | Imagem exata de cada formulário (as 50 primeiras) |
| `comandos.zpl` (ou a extensão da linguagem) | Os bytes que seriam enviados |
| `comandos-legiveis.txt` | Os mesmos comandos, com as imagens resumidas |
| `resumo.txt` | Impressora, medidas e quantidades, com a indicação de que nada foi impresso |

## Como a fidelidade é verificada

- Os testes de ZPL e EPL2 **interpretam os comandos gerados**, redesenham a etiqueta em uma impressora virtual e comparam o resultado, ponto a ponto, com a imagem da visualização.
- Os códigos desenhados são lidos de volta por um decodificador e comparados com padrões de referência.
- O envio por rede é testado com um servidor local que recebe os bytes, e o envio pelo Windows, com uma fila que grava em arquivo.

Esses testes provam que o programa envia o que mostra. Não provam como a L42 Pro Full interpreta os comandos, que é o objetivo do [plano de teste físico](plano-de-teste-fisico.md).

## Incluir uma linguagem

1. Acrescente o valor em `PrinterLanguage`.
2. Implemente `INativeLabelGenerator`: `Check` devolve as limitações, e `Generate`, os comandos. Use `SceneDecomposer` e `PrintSequencer`.
3. Registre a classe em `DependencyInjection.AddPrinting`.
4. Declare a linguagem nos modelos que a aceitam, com o nível de evidência e a fonte.
5. Escreva um interpretador de teste, como `ZplInterpreter`, e compare o desenho com a visualização.
