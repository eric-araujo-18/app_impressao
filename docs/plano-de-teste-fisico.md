# Plano de teste físico

Roteiro para homologar o LabelStudio com uma impressora de verdade. Foi escrito para a Elgin L42 Pro Full e serve, com poucos ajustes, para outros modelos. Reserve cerca de uma hora.

**Nenhum item deste plano foi executado até dezembro de 2026.** O desenvolvimento foi feito sem o equipamento. Até que alguém complete o roteiro, trate a impressão direta como não confirmada.

## Material

- Impressora. Anote a versão do firmware, se o utilitário da Elgin ou o autoteste a mostrar. Para imprimir o autoteste, segure FEED e solte depois de 1 piscada verde.
- Rolo com uma etiqueta por linha, como 100 × 50 mm, e rolo com duas ou três colunas.
- Ribbon, se o papel não for térmico.
- Régua com divisões de 0,5 mm.
- Leitor de código de barras ou aplicativo de leitura no celular.

## Registro

| Campo | Valor |
| --- | --- |
| Data e responsável | |
| Versão do LabelStudio | |
| Modelo, firmware e resolução da cabeça | |
| Conexão e versão do driver | |
| Papel, ribbon, velocidade e densidade | |

## Roteiro

### 1. Conexão e utilitários

| # | Ação | Resultado esperado | OK? |
| --- | --- | --- | --- |
| 1.1 | Abrir o programa pela primeira vez com o driver instalado | A L42 Pro Full é reconhecida e selecionada | |
| 1.2 | **Avançar uma etiqueta** | Avança uma etiqueta e para no corte | |
| 1.3 | **Calibrar o sensor** | Avança algumas etiquetas; depois, 1.2 para no lugar certo | |
| 1.4 | Por rede ou serial, **Consultar situação** com a impressora pronta, sem papel e em pausa | A mensagem corresponde a cada estado | |

### 2. Linguagens

Com a mesma etiqueta de teste, em cada linguagem:

| # | Linguagem | Resultado esperado | OK? |
| --- | --- | --- | --- |
| 2.1 | ZPL | Igual à visualização | |
| 2.2 | Driver do Windows | Igual à visualização | |
| 2.3 | EPL2 | Igual à visualização | |
| 2.4 | PPLB | Igual à visualização | |
| 2.5 | PPLA | Texto nas fontes internas, posições próximas, códigos legíveis | |

Se sair texto solto, anote a linguagem e o firmware. A impressora não reconheceu os comandos.

### 3. Posição e escala

| # | Ação | Resultado esperado | OK? |
| --- | --- | --- | --- |
| 3.1 | **Imprimir teste…** e medir a régua impressa | 20 mm, com tolerância de 0,5 mm | |
| 3.2 | Medir a moldura até as bordas | 2 mm de cada lado; anote a diferença | |
| 3.3 | Usar o assistente de **Calibração da posição** e repetir | 2 mm, com tolerância de 0,5 mm, nas bordas esquerda e de cima | |
| 3.4 | Imprimir 20 cópias | A posição não anda de uma etiqueta para outra | |
| 3.5 | Imprimir um texto que ocupe os 108 mm | Nada é cortado nas laterais | |

### 4. Uma, duas e três etiquetas

| # | Ação | Resultado esperado | OK? |
| --- | --- | --- | --- |
| 4.1 | Duas lado a lado, iguais | Cada uma centrada no seu adesivo | |
| 4.2 | Três lado a lado, com produtos diferentes | Ordem e conteúdo iguais aos da visualização | |
| 4.3 | Cinco produtos em rolo de três colunas | Duas linhas; a última posição fica em branco | |
| 4.4 | Duas, uma abaixo da outra, em adesivos separados | Cada adesivo recebe uma etiqueta | |
| 4.5 | Composição mais larga que 108 mm | O programa impede o envio e explica | |

### 5. Códigos de barras

Imprima cada formato no menor tamanho que o programa aceita sem aviso e leia com o leitor.

| # | Formato | Valor lido igual ao digitado? |
| --- | --- | --- |
| 5.1 | EAN‑13 | |
| 5.2 | EAN‑8 | |
| 5.3 | UPC‑A | |
| 5.4 | CODE 128 com letras e números | |
| 5.5 | CODE 39 | |
| 5.6 | Um dos formatos, com a etiqueta girada em 90° | |

### 6. Ajustes e falhas

| # | Ação | Resultado esperado | OK? |
| --- | --- | --- | --- |
| 6.1 | Densidade 5, 15 e 25 | Impressão cada vez mais escura | |
| 6.2 | Velocidade 2 e 4 | Diferença perceptível, sem perda de legibilidade | |
| 6.3 | Térmica direta e transferência térmica | O método muda de fato | |
| 6.4 | Desligar a impressora e imprimir | "Na fila do Windows" ou "Falhou", nunca sucesso | |
| 6.5 | Retirar o papel durante um lote | A impressora para; o lote continua depois da reposição | |
| 6.6 | Desconectar o cabo de rede durante o envio | "Falhou", com mensagem compreensível | |

### 7. Fidelidade

Salve a visualização como PDF, imprima em papel comum em tamanho real e coloque ao lado da etiqueta. Fontes, quebras de linha, destaques e posições devem coincidir.

## Depois do teste

1. Anexe o registro preenchido e as fotos a uma issue.
2. Atualize o nível de evidência das linguagens em `ElginL42ProFull.cs` e a situação em [Elgin L42 Pro Full](elgin-l42-pro-full.md).
3. Para cada falha, salve os comandos pela visualização (**Salvar em arquivo › Comandos**) e anexe o arquivo.
