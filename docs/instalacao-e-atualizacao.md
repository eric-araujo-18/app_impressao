# Instalação e atualização

## Requisitos

- Windows 10 ou 11, 64 bits.
- Cerca de 250 MB livres.
- Para imprimir direto, uma impressora instalada no Windows ou acessível pela rede ou pela serial.

Não é preciso instalar o .NET, ter internet nem criar conta.

## Instalar

### Com o instalador

1. Abra `LabelStudio-x.y.z-win-x64.msi`.
2. Se o Windows mostrar "O Windows protegeu o computador", clique em **Mais informações** e em **Executar assim mesmo**. O arquivo ainda não tem assinatura digital.
3. Aceite a licença e clique em **Instalar**. Não é pedida senha de administrador: o programa é instalado só para o seu usuário, em `%LOCALAPPDATA%\Programs\LabelStudio`.

Para instalar em vários computadores sem mostrar telas:

```powershell
msiexec /i LabelStudio-x.y.z-win-x64.msi /qn
```

### Sem instalador

1. Extraia a pasta inteira de `LabelStudio-x.y.z-win-x64.zip` para onde quiser.
2. Abra `LabelStudio.exe`.

### Conferir o arquivo

`SHA256SUMS.txt` traz a soma de verificação de cada arquivo. Para comparar:

```powershell
Get-FileHash LabelStudio-x.y.z-win-x64.msi
```

## Primeira abertura

O programa cria o banco de dados, grava cinco modelos de exemplo e adiciona o simulador. Se encontrar uma Elgin L42 Pro Full instalada no Windows, ela já fica selecionada. Nada é impresso sem que você peça.

## Atualizar

Os dados ficam fora da pasta do programa e são mantidos.

- **Instalador:** feche o LabelStudio e abra o MSI novo. Ele substitui a versão anterior.
- **Sem instalador:** feche o LabelStudio e substitua a pasta pela nova.

Quando o formato do banco muda, o programa guarda antes uma cópia em `Cópias de segurança`. Não é possível instalar uma versão antiga por cima de uma nova. Se um banco mais novo for aberto por um programa mais antigo, ele avisa e não altera nada.

## Onde ficam os dados

Em `%LOCALAPPDATA%\LabelStudio`. Em **Configurações › Seus dados** você pode:

| Ação | O que acontece |
| --- | --- |
| **Abrir pasta** | Mostra os arquivos |
| **Mudar de pasta…** | Copia os dados para o novo lugar e reinicia o programa. Os arquivos antigos não são apagados. |
| **Fazer cópia de segurança…** | Grava tudo em um arquivo `.lsbackup` |
| **Restaurar cópia…** | Substitui os dados atuais pelos da cópia, depois de guardar os atuais |

Para trocar de computador, faça uma cópia no antigo e restaure-a no novo. A pasta de dados precisa ficar no próprio computador ou em uma unidade ligada a ele: pastas de rede são recusadas, porque o banco pode ser danificado.

Para deixar os dados em outro lugar sem mudar a configuração, por exemplo em um pen drive, defina a variável de ambiente `LABELSTUDIO_DATA` com o caminho da pasta.

## Desinstalar

Em **Configurações do Windows › Aplicativos**, remova o LabelStudio. Na versão sem instalador, apague a pasta.

Os seus dados são mantidos. Para apagá-los também, exclua `%LOCALAPPDATA%\LabelStudio`. Isso não pode ser desfeito.

## Para quem distribui: gerar uma versão

No Windows, com o SDK do .NET 10:

```powershell
powershell -ExecutionPolicy Bypass -File scripts/publicar.ps1
```

| Opção | Efeito |
| --- | --- |
| `-Versao 1.1.0` | Usa essa versão em vez da que está em `Directory.Build.props` |
| `-SemTestes` | Não executa os testes |
| `-SemInstalador` | Gera só o programa e o ZIP |

O resultado vai para `artifacts`, que é apagada e recriada e não entra no repositório:

| Arquivo | Conteúdo |
| --- | --- |
| `LabelStudio\LabelStudio.exe` | Programa autocontido, com a pasta `Licenças` |
| `LabelStudio-x.y.z-win-x64.zip` | O mesmo conteúdo, para usar sem instalar |
| `LabelStudio-x.y.z-win-x64.msi` | Instalador |
| `SHA256SUMS.txt` | Somas de verificação |

Aumente a versão a cada distribuição, porque o instalador só substitui versões anteriores. O `UpgradeCode` em `installer/Package.wxs` nunca deve mudar.

Para eliminar o aviso do Windows, assine `LabelStudio.exe` e o MSI com um certificado de assinatura de código. O certificado e a senha não devem entrar no repositório.

### Conferência antes de publicar

1. Em um computador ou máquina virtual sem o .NET, instale o MSI e abra o programa.
2. Crie um produto, monte uma etiqueta e imprima no simulador.
3. Instale a versão seguinte por cima e confira se o produto e o histórico continuam lá.
4. Desinstale e confira se os atalhos sumiram e se a pasta de dados ficou.
5. Com uma impressora, siga o [plano de teste físico](plano-de-teste-fisico.md).
