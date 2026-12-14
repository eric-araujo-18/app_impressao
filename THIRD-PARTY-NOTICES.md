# Componentes de terceiros

O LabelStudio é distribuído sob a licença MIT (arquivo `LICENSE`). O executável publicado inclui os componentes abaixo, cada um
com a própria licença. Os textos completos acompanham o programa na pasta `Licenças` e também estão nos endereços indicados.

| Componente | Uso no LabelStudio | Licença | Origem |
| --- | --- | --- | --- |
| .NET 10 e WPF | Ambiente de execução e interface | MIT | https://github.com/dotnet/runtime e https://github.com/dotnet/wpf |
| Entity Framework Core 10 e Microsoft.Data.Sqlite | Banco de dados | MIT | https://github.com/dotnet/efcore |
| Microsoft.Extensions (injeção de dependência e logs) | Montagem dos serviços e registro local | MIT | https://github.com/dotnet/runtime |
| System.IO.Ports | Impressoras na porta serial | MIT | https://github.com/dotnet/runtime |
| CommunityToolkit.Mvvm | Padrão MVVM | MIT | https://github.com/CommunityToolkit/dotnet |
| SkiaSharp | Desenho das etiquetas | MIT | https://github.com/mono/SkiaSharp |
| Skia | Motor gráfico usado pelo SkiaSharp | BSD de 3 cláusulas | https://skia.org |
| ZXing.Net | Códigos de barras | Apache 2.0 | https://github.com/micjahn/ZXing.Net |
| SQLitePCLRaw | Acesso nativo ao SQLite | Apache 2.0 | https://github.com/ericsink/SQLitePCL.raw |
| SQLite | Banco de dados embutido | Domínio público | https://sqlite.org/copyright.html |

A biblioteca nativa do SkiaSharp incorpora ainda FreeType, HarfBuzz, libpng, libjpeg-turbo, libwebp, zlib e outras; os avisos de cada
uma estão em `Licenças/Skia.txt`. Os avisos dos componentes embutidos no .NET estão em `Licenças/Plataforma .NET.txt`.

A licença Apache 2.0, aplicável ao ZXing.Net e ao SQLitePCLRaw, está em `Licenças/Apache-2.0.txt` (no repositório,
`docs/licencas/Apache-2.0.txt`). Nenhum dos dois foi modificado.

Usados apenas para desenvolver, sem fazer parte do programa distribuído: xUnit (Apache 2.0), WiX Toolset 5 (MS-RL) e dotnet-ef (MIT).

## Componentes sob a licença MIT

- .NET, WPF, Entity Framework Core, Microsoft.Data.Sqlite, Microsoft.Extensions e System.IO.Ports: Copyright (c) .NET Foundation and
  Contributors
- CommunityToolkit.Mvvm: Copyright (c) .NET Foundation and Contributors
- SkiaSharp: Copyright (c) 2015-2016 Xamarin, Inc.; Copyright (c) 2017-2018 Microsoft Corporation

> Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation files (the
> "Software"), to deal in the Software without restriction, including without limitation the rights to use, copy, modify, merge, publish,
> distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do so, subject to
> the following conditions:
>
> The above copyright notice and this permission notice shall be included in all copies or substantial portions of the Software.
>
> THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF
> MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR
> ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH
> THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.

## Marcas

Elgin, Zebra, Argox, Windows e os demais nomes citados pertencem aos respectivos titulares. O LabelStudio é um projeto independente,
sem vínculo com os fabricantes das impressoras. As linguagens de impressão foram implementadas a partir de documentação pública.
