# Elgin L42 Pro Full

Este documento registra o que o LabelStudio sabe sobre a impressora, de onde veio cada informação e o que ainda precisa ser confirmado no equipamento. Serve para quem mantém o código e para quem vai homologar a impressão.

**Situação em dezembro de 2026:** nenhum comando foi testado em uma L42 Pro Full física. O [plano de teste físico](plano-de-teste-fisico.md) diz o que conferir.

## Capacidades

| Característica | Valor | Uso no programa |
| --- | --- | --- |
| Resolução | 203 dpi de fábrica; 300 dpi com cabeça opcional | Define a grade de pontos do desenho |
| Largura máxima de impressão | 108 mm a 203 dpi; 106 mm a 300 dpi | Impede o envio quando a composição é mais larga |
| Largura do papel | 20 a 111 mm | Aviso abaixo de 20 mm |
| Altura da etiqueta | 8 a 2000 mm; 30 a 200 mm com Peel Off | Impede o envio fora da faixa |
| Comprimento máximo impresso | 2286 mm a 203 dpi; 1524 mm a 300 dpi | Impede o envio acima do limite |
| Velocidade | 2, 3 ou 4 pol./s | Opções da tela |
| Densidade | 0 a 30 | Opções da tela |
| Papel | Gap, tarja preta ou contínuo, alinhado à esquerda | Tipo de sensor |
| Método | Térmica direta ou transferência térmica | Opções da tela |
| Conexões | USB, serial DB‑9 (9600, 8N1) e Ethernet (porta 9100) | Fila do Windows, serial ou rede |
| Linguagens | PPLA, PPLB, EPL, EPL2, ZPL e ZPL2, com reconhecimento automático | Lista de linguagens |

Os valores vêm da ficha técnica [1] e do manual do usuário, revisão de abril de 2022 [2]. Estão em [`ElginL42ProFull.cs`](../src/LabelStudio.Infrastructure/Printers/Elgin/ElginL42ProFull.cs).

Duas observações do material da Elgin influenciaram o projeto:

- **Firmware antigo pode não ter ZPL.** O guia de atualização [3], escrito para a L42 Pro, existe justamente para que a impressora passe a reconhecer a linguagem. Se a etiqueta sair como texto solto, atualize o firmware ou use EPL2 ou o driver do Windows.
- **Imagens carregadas em PPLA só aparecem depois de reiniciar a impressora** [4]. Por isso o texto em PPLA usa as fontes internas, e não imagens.

## Grau de confirmação

Cada linguagem e cada comando utilitário declara no código a origem da informação (`EvidenceLevel`), e a tela da impressora mostra a explicação ao lado da escolha.

| Nível | Significado |
| --- | --- |
| `VendorDriver` | O driver oficial da Elgin para este modelo usa o comando |
| `VendorDocumentation` | A Elgin documenta o comando para esta linha de impressoras |
| `LanguageReference` | A Elgin declara emular a linguagem, e o comando segue a referência pública dela |

| Linguagem | Nível | Quando usar |
| --- | --- | --- |
| ZPL | `VendorDriver` | Sempre que possível. É o padrão. |
| Driver do Windows | `VendorDriver` | Quando o envio direto não funcionar, ou quando outro programa já depende das configurações do driver |
| EPL2 | `LanguageReference` | Firmware sem ZPL |
| PPLB | `LanguageReference` | Firmware sem ZPL, se EPL2 não responder bem |
| PPLA | `VendorDocumentation` | Último recurso, por causa das fontes internas |

## Comandos enviados

### ZPL

O driver oficial para Linux, versão 1.0.1 [4], gera ZPL para este modelo. Os comandos abaixo marcados com "driver" aparecem no código dele.

| Finalidade | Comando | Origem |
| --- | --- | --- |
| Largura da etiqueta | `^PW` | Driver |
| Térmica direta ou transferência | `^MTD`, `^MTT` | Driver |
| Gap, tarja preta ou contínuo | `^MNY`, `^MNM`, `^MNN^LL` | Driver |
| Ajuste do corte | `~TA` | Driver |
| Destacar ou Peel Off | `^MMT`, `^MMP` | Driver |
| Velocidade e densidade | `^PR`, `~SD` | Driver |
| Imagem | `^GFB` (binária) | Driver |
| Imagem pela serial | `^GFA` (hexadecimal) | Referência ZPL II [5] |
| Cópias | `^PQ` | Driver |
| Origem, linhas e molduras | `^LH`, `^FO`, `^GB` | Referência ZPL II [5] |
| Códigos de barras | `^BY` com `^BE`, `^B8`, `^BU`, `^B3`, `^BC` | Referência ZPL II [5] |

Um ajuste marcado como "Ajustada na impressora" não gera comando, e vale o que está gravado no equipamento. Nada é gravado de forma permanente: o programa não envia `^JU`.

O comprimento (`^LL`) só é enviado em papel contínuo. Com gap ou tarja preta, vale o que a impressora mediu na calibração do sensor.

### EPL2 e PPLB

As duas linguagens compartilham a sintaxe. Os comandos seguem o manual EPL2 [6] e o manual PPLB [8]: `N`, `R`, `q`, `Q`, `S`, `D`, `O`, `ZT`, `LO`, `B`, `GW` e `P`. Diferenças e cuidados:

- O Peel Off é `OP` em EPL2 e `ON` em PPLB.
- A densidade vai de 0 a 15 nessas linguagens; a escala de 0 a 30 da impressora é convertida.
- Em `GW`, o bit 1 significa branco, e a imagem começa em uma coluna múltipla de 8.
- Códigos de barras girados são enviados como imagem, porque a posição de referência do comando `B` varia entre emulações.

### PPLA

Segue o manual PPLA [7], em unidades de 0,1 mm: `<STX>m`, `<STX>e`, `<STX>r`, `<STX>c`, `<STX>M`, `<STX>KW`, `<STX>MTD`, `<STX>MTT`, `<STX>L` e, dentro da etiqueta, `D`, `A2`, `H`, `P`, `Q` e `E`. No fim, `<STX>n` devolve a unidade padrão. Acentos são trocados pela letra sem acento, e o programa avisa antes de imprimir.

### Utilitários

| Recurso | Comando | Origem |
| --- | --- | --- |
| Avançar uma etiqueta | `<STX>F` seguido de dois CR | Biblioteca E1 Etiqueta, da Elgin [4] |
| Consultar a situação | `<SOH>A`, com resposta de oito letras Y ou N | Comando no manual PPLA [7]; formato da resposta na documentação da Elgin [4] |
| Calibrar o sensor, em ZPL | `~JC` | Referência ZPL II [5] |
| Calibrar o sensor, em EPL2 e PPLB | `xa` | Referência EPL2 [6] |

A resposta da consulta indica, nesta ordem: processando comandos, sem etiquetas, sem ribbon, imprimindo um lote, imprimindo, em pausa e etiqueta aguardando retirada. A consulta só existe por rede e serial, porque a fila do Windows não devolve a resposta.

Quando não há comando documentado para a linguagem escolhida, como a calibração em PPLA, o programa mostra os passos no painel em vez de arriscar um comando.

### O que ficou de fora

O utilitário da Elgin configura a impressora com comandos proprietários (`setval`) que não estão documentados. O LabelStudio não os reproduz. Para atualizar o firmware ou mudar o endereço de rede, use o utilitário da Elgin.

## Painel da impressora

### Botão FEED

| Ação | Resultado |
| --- | --- |
| Um toque | Avança uma etiqueta; durante a impressão, pausa e continua |
| Soltar depois de 1 piscada verde | Imprime o autoteste, com as configurações internas |
| Soltar depois de 2 piscadas | Calibra o sensor |
| Soltar depois de 3 piscadas | Volta a serial para 9600 bps |
| Soltar depois de 4 piscadas | Restaura a configuração de fábrica |
| Soltar depois de 5 piscadas | Imprime o gráfico do sensor |

A calibração deu certo quando as luzes RIBBON e ETIQUETA piscam rapidamente no final. Se não piscarem, a impressora passa a tratar o papel como contínuo: confira a guia e o sensor e repita.

### Luzes

| Luz | Significado |
| --- | --- |
| Verde acesa | Pronta |
| Verde piscando | Em pausa ou esperando a retirada da etiqueta |
| ETIQUETA piscando | As etiquetas acabaram ou o sensor não as encontra |
| RIBBON piscando | O ribbon acabou ou o sensor não o encontra |
| RIBBON acesa | Térmica direta com ribbon instalado |
| Todas piscando juntas | Cabeça quente demais |

### Material

- Posição de fábrica do sensor, toda à esquerda: gap. Deslocado para a direita, ele lê por reflexão, e o tipo de papel deve ser **Tarja preta**.
- Papel comum pede ribbon de cera. Etiqueta sintética pede ribbon de resina ou misto.
- Para limpar a cabeça, desligue a impressora, espere pelo menos um minuto até ela esfriar e use algodão levemente umedecido em álcool isopropílico.

## Fontes

1. [Ficha técnica da L42 Pro Full](https://www.dicomp.com.br/downloads/materiais_apoio/datasheet/33439-1.pdf)
2. [Manual do usuário da L42 Pro Full, revisão de abril de 2022](https://www.dicomp.com.br/downloads/materiais_apoio/datasheet/33439-2.pdf)
3. [Manual de atualização da impressora Elgin L42 Pro](https://m.media-amazon.com/images/G/32/FBAOnsite/Manual_de_atualizacao_da_Impressora_Elgin_L42_Pro.pdf)
4. Elgin Developer Community: [repositório de impressoras](https://github.com/ElginDeveloperCommunity/Impressoras), com o driver para Linux, a biblioteca E1 Etiqueta e o procedimento de carga de imagem, e a [documentação da biblioteca](https://elgindevelopercommunity.github.io/group___m0.html)
5. [Referência ZPL II, da Zebra](https://www.zebra.com/content/dam/zebra/manuals/printers/common/programming/zpl-zbi2-pm-en.pdf)
6. [Referência EPL2, da Zebra](https://www.zebra.com/content/dam/support-dam/en/documentation/unrestricted/guide/software/epl2-pm-en.pdf)
7. [Manual de programação PPLA](https://a-one.uz/pdf/PPLA_Programmer_manual_MercurySeries.pdf)
8. [Manual de programação PPLB](https://a-one.uz/pdf/PPLB_Programmer_manual_MercurySeries.pdf)
