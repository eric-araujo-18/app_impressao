# Exemplos

## Modelos para importar

Em **Modelos salvos**, clique em **Importar…** e escolha o arquivo `.lsmodelo`. Estes modelos complementam os cinco que já vêm com o programa.

| Arquivo | Medida | Resultado |
| --- | --- | --- |
| [etiqueta-de-gondola-80x40.lsmodelo](etiqueta-de-gondola-80x40.lsmodelo) | 80 × 40 mm, uma por linha | ![Etiqueta de gôndola](etiqueta-de-gondola-80x40.png) |
| [tag-de-roupa-50x80.lsmodelo](tag-de-roupa-50x80.lsmodelo) | 50 × 80 mm, uma por linha, com espaço em cima para o furo | ![Tag de roupa](tag-de-roupa-50x80.png) |
| [preco-pequeno-33x22-tres-por-linha.lsmodelo](preco-pequeno-33x22-tres-por-linha.lsmodelo) | 33 × 22 mm, três por linha | ![Preço pequeno, três por linha](preco-pequeno-33x22-tres-por-linha.png) |

As imagens foram geradas pelo próprio programa, a 203 dpi, com dados fictícios. O arquivo é um texto JSON com as medidas em milímetros, e não contém dados de produtos.

## Configurações de impressora

Use estes valores em **Impressoras › Adicionar impressora**.

| Campo | Elgin por USB | Elgin pela rede | Elgin pela serial |
| --- | --- | --- | --- |
| Como está ligada | Instalada no Windows | Direto pela rede | Porta serial |
| Conexão | A fila criada pelo driver | Endereço da impressora e porta 9100 | Porta COM e 9600 bps |
| Linguagem | ZPL | ZPL | ZPL |
| Resolução | 203 dpi | 203 dpi | 203 dpi |
| Consultar a situação | Indisponível | Disponível | Disponível |

O endereço de rede é definido no utilitário da Elgin, com a impressora ligada por USB, na aba **Ethernet** (capítulo 12.5 do manual). Pela serial, etiquetas com muito texto demoram mais, porque as letras são enviadas como imagem.

## Configurações de rolo

| Rolo | Largura × altura | Etiquetas por vez | Espaço | Largura total |
| --- | --- | --- | --- | --- |
| 33 × 22 mm, 3 colunas | 33 × 22 | 3, lado a lado | 2 mm | 103 mm |
| 50 × 30 mm, 2 colunas | 50 × 30 | 2, lado a lado | 2 mm | 102 mm |
| 100 × 50 mm, 1 coluna | 100 × 50 | 1 | – | 100 mm |
| 40 × 60 mm, 3 colunas | 40 × 60 | 3, lado a lado | 2 mm | 124 mm: **não cabe** na L42 Pro Full |

Meça o seu rolo: o espaço entre colunas varia de um fabricante para outro. Se houver papel sobrando antes da primeira etiqueta, informe-o em **Borda do rolo à esquerda**.

## Comandos gerados

[etiqueta-de-gondola-80x40.zpl](etiqueta-de-gondola-80x40.zpl) é a etiqueta de gôndola em ZPL, com as imagens em hexadecimal, como é enviada pela serial. O mesmo conteúdo, resumido:

```text
^XA
^PW640                                          largura: 80 mm a 203 dpi
^XZ
^XA
^LH0,0
^FO16,112^GB608,4,4^FS                          linha sob o nome do produto
^FO69,136^BY2,2.0,102
^BEN,102,N,N^FD789123456789^FS                  EAN-13 desenhado pela impressora
^FO18,46^GFA,2065,2065,59,[imagem]^FS           nome do produto
…
^PQ1                                            uma cópia
^XZ
```

Para ver os comandos de qualquer etiqueta, abra **Visualizar impressão › Comandos enviados à impressora**.
