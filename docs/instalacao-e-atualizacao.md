# Instalação e atualização

O LabelStudio e o StockManager são distribuídos juntos, na mesma versão: o instalador e o ZIP trazem os dois. Eles ficam na mesma
pasta, porque é ali que um encontra o outro, e usam os mesmos dados.

## Requisitos

- Windows 10 ou 11, 64 bits.
- Cerca de 500 MB livres.
- Para imprimir direto, uma impressora instalada no Windows ou acessível pela rede ou pela serial.

Não é preciso instalar o .NET, ter internet nem criar conta.

## Instalar

### Com o instalador

1. Abra `LabelStudio-x.y.z-win-x64.msi`.
2. Se o Windows mostrar "O Windows protegeu o computador", clique em **Mais informações** e em **Executar assim mesmo**. O arquivo ainda não tem assinatura digital.
3. Aceite a licença e clique em **Instalar**. Não é pedida senha de administrador: os programas são instalados só para o seu usuário, em `%LOCALAPPDATA%\Programs\LabelStudio`, com atalhos do LabelStudio e do StockManager no menu Iniciar e na área de trabalho.

Para instalar em vários computadores sem mostrar telas:

```powershell
msiexec /i LabelStudio-x.y.z-win-x64.msi /qn
```

### Sem instalador

1. Extraia a pasta inteira de `LabelStudio-x.y.z-win-x64.zip` para uma pasta do computador.
2. Abra `LabelStudio.exe` ou `StockManager.exe`. Mantenha os dois na mesma pasta: o StockManager chama o LabelStudio que estiver ao lado dele.

### Conferir o arquivo

`SHA256SUMS.txt` traz a soma de verificação de cada arquivo. Para comparar:

```powershell
Get-FileHash LabelStudio-x.y.z-win-x64.msi
```

## Primeira abertura

O primeiro aplicativo aberto cria o banco de dados e grava cinco modelos de exemplo. O LabelStudio adiciona o simulador e, se encontrar uma Elgin L42 Pro Full instalada no Windows, já a deixa selecionada. Nada é impresso sem que você peça.

O StockManager pede para criar o administrador da loja e mostra um código de recuperação. Anote o código e guarde-o longe do computador: com ele, o administrador troca a senha esquecida. Enquanto não houver usuários, o LabelStudio funciona como antes. Depois, ele continua abrindo e imprimindo sem senha, mas pede autorização para alterar produtos, fazer ou restaurar cópias e mudar a pasta de dados. O uso do dia a dia está no [guia do StockManager](stockmanager/guia-do-usuario.md).

## Atualizar

Os dados ficam fora da pasta do programa e são mantidos.

- **Instalador:** feche os dois aplicativos e abra o MSI novo. Ele substitui a versão anterior.
- **Sem instalador:** feche os dois aplicativos e substitua a pasta pela nova.

Quando o formato do banco muda, o primeiro aplicativo aberto guarda antes uma cópia em `Cópias de segurança`, com "antes da atualização" no nome. Não é possível instalar uma versão antiga por cima de uma nova. Se um banco mais novo for aberto por um programa mais antigo, ele avisa e não altera nada.

**Da 1.0.0 para a 1.1.0.** O instalador da 1.1.0 substitui o LabelStudio 1.0.0 e acrescenta o StockManager. Na primeira abertura, cada produto já cadastrado passa ao cadastro novo como um produto de uma variação, com o mesmo nome, código, preço, tamanho, cor e código de barras, e continua aparecendo no LabelStudio. O saldo começa em zero, porque a 1.0.0 não controlava estoque: lance as quantidades no StockManager, com **Entrada** ou **Ajustar saldo**. Modelos, histórico de impressão, impressoras e configurações não mudam. Depois disso, o LabelStudio 1.0.0 não abre mais esses dados: use a 1.1.0 nos dois aplicativos.

**Da 1.1.0 para a 1.2.0.** Instale o MSI por cima. Na primeira abertura, o banco ganha as tabelas do caixa e dos recebimentos, depois
de guardar a cópia "antes da atualização". As vendas, os produtos e o estoque não mudam. As formas Carnê, Cheque e Fiado passam a
aparecer na venda, e os funcionários que já vendiam passam a poder abrir e fechar o caixa; as duas coisas podem ser desfeitas em
**Ajustes**. O caixa começa fechado: abra-o em **Caixa** com o troco que estiver na gaveta.

**Da 1.2.0 para a 1.3.0.** Instale o MSI por cima. Na primeira abertura, o banco ganha as tabelas de fornecedores e de contas a
pagar, depois de guardar a cópia "antes da atualização", e cada fornecedor já digitado nos produtos vira um cadastro. Vendas,
produtos, estoque, parcelas e caixas não mudam. Só o administrador vê **A Pagar** no começo: dê a permissão de contas a pagar e a de
fornecedores aos funcionários que cuidarem disso, em **Ajustes > Usuários**. Depois disso, a 1.2.0 não abre mais esses dados.

**Da 1.3.0 para a 1.3.1.** Instale o MSI por cima. O banco não muda, e a 1.3.0 continua abrindo os mesmos dados. As exportações
passam a sair em planilhas do Excel (`.xlsx`) em vez de CSV; os CSV já salvos continuam podendo ser importados.

## Onde ficam os dados

Em `%LOCALAPPDATA%\LabelStudio`, para os dois aplicativos. No LabelStudio, em **Configurações › Seus dados**, você pode:

| Ação | O que acontece |
| --- | --- |
| **Abrir pasta** | Mostra os arquivos |
| **Mudar de pasta…** | Copia os dados para o novo lugar e reinicia o programa. Os arquivos antigos não são apagados. |
| **Fazer cópia de segurança…** | Grava tudo em um arquivo `.lsbackup` |
| **Restaurar cópia…** | Substitui os dados atuais pelos da cópia, depois de guardar os atuais |

No StockManager, a tela **Cópias de segurança** faz as mesmas cópias e também as automáticas: uma por dia ou por semana, guardando as mais recentes, com o histórico de cada uma. As cópias são conferidas logo depois de gravadas e trazem tudo: produtos, estoque, vendas, clientes, usuários, etiquetas e configurações.

Restaurar substitui os dados dos dois aplicativos. Por isso, o outro aplicativo precisa estar fechado, e só um administrador restaura. Os dados atuais são guardados em `Cópias de segurança` antes da troca, com "antes da restauração" no nome, e o aplicativo reinicia.

Para trocar de computador, faça uma cópia no antigo e restaure-a no novo. A pasta de dados precisa ficar no próprio computador ou em uma unidade ligada a ele: pastas de rede são recusadas, porque o banco pode ser danificado. Os dois aplicativos foram feitos para funcionar juntos no mesmo computador, e não para vários computadores ao mesmo tempo.

Para deixar os dados em outro lugar sem mudar a configuração, por exemplo em um pen drive, defina a variável de ambiente `LABELSTUDIO_DATA` com o caminho da pasta.

## Desinstalar

Em **Configurações do Windows › Aplicativos**, remova o LabelStudio. O StockManager sai junto. Na versão sem instalador, apague a pasta.

Os seus dados são mantidos. Para apagá-los também, exclua `%LOCALAPPDATA%\LabelStudio`. Isso não pode ser desfeito.

## Para quem distribui: gerar uma versão

No Windows, com o SDK do .NET 10:

```powershell
powershell -ExecutionPolicy Bypass -File scripts/publicar.ps1
```

| Opção | Efeito |
| --- | --- |
| `-Versao 1.1.0` | Usa essa versão em vez da que está em `Directory.Build.props` |
| `-SemTestes` | Não executa os testes dos quatro projetos |
| `-SemInstalador` | Gera só o programa e o ZIP |

O resultado vai para `artifacts`, que é apagada e recriada e não entra no repositório. Guarde antes o que quiser manter dela, como os arquivos de uma versão anterior:

| Arquivo | Conteúdo |
| --- | --- |
| `LabelStudio\LabelStudio.exe` e `LabelStudio\StockManager.exe` | Os dois programas autocontidos, com a pasta `Licenças` |
| `LabelStudio-x.y.z-win-x64.zip` | O mesmo conteúdo, para usar sem instalar |
| `LabelStudio-x.y.z-win-x64.msi` | Instalador |
| `SHA256SUMS.txt` | Somas de verificação |

Aumente a versão a cada distribuição, porque o instalador só substitui versões anteriores. O `UpgradeCode` em `installer/Package.wxs` nunca deve mudar.

A versão do MSI é a do `LabelStudio.exe`; os dois executáveis recebem sempre a mesma versão.

Para eliminar o aviso do Windows, assine `LabelStudio.exe`, `StockManager.exe` e o MSI com um certificado de assinatura de código. O certificado e a senha não devem entrar no repositório.

### Conferência antes de publicar

1. Em um computador ou máquina virtual sem o .NET, instale o MSI da versão anterior e cadastre alguns produtos no LabelStudio.
2. Instale a versão nova por cima. Confira se os produtos continuam lá, no LabelStudio e no StockManager, e se a cópia "antes da atualização" foi criada.
3. No StockManager, crie o administrador, cadastre um produto com tamanhos e cores e peça as etiquetas. No LabelStudio, imprima no simulador.
4. Registre uma venda e faça uma cópia de segurança.
5. Desinstale e confira se os atalhos dos dois sumiram e se a pasta de dados ficou.
6. Com uma impressora, siga o [plano de teste físico](plano-de-teste-fisico.md).
