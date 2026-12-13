using LabelStudio.Domain.Enums;

namespace LabelStudio.Application.Scenes;

/// <summary>Código de barras codificado, independente de tamanho físico.</summary>
public sealed class BarcodeSymbol
{
    private readonly bool[] _modules;

    public BarcodeSymbol(BarcodeSymbology symbology, string data, bool[] modules, int leftQuietModules, int rightQuietModules)
    {
        ArgumentNullException.ThrowIfNull(modules);
        Symbology = symbology;
        Data = data;
        _modules = modules;
        LeftQuietModules = leftQuietModules;
        RightQuietModules = rightQuietModules;
    }

    public BarcodeSymbology Symbology { get; }

    /// <summary>Valor completo, incluindo o dígito verificador nas simbologias que o exigem.</summary>
    public string Data { get; }

    /// <summary>Módulos da esquerda para a direita; verdadeiro é preto.</summary>
    public IReadOnlyList<bool> Modules => _modules;

    /// <summary>
    /// Valores dos caracteres CODE 128, do início até o último dado, sem verificação nem parada. Permite que a linguagem
    /// nativa reproduza exatamente o mesmo símbolo. Vazio nas demais simbologias.
    /// </summary>
    public IReadOnlyList<int> Codewords { get; init; } = [];

    /// <summary>Espaço em branco obrigatório à esquerda, em módulos.</summary>
    public int LeftQuietModules { get; }

    /// <summary>Espaço em branco obrigatório à direita, em módulos.</summary>
    public int RightQuietModules { get; }

    /// <summary>Largura total com as zonas de silêncio, em módulos.</summary>
    public int TotalModules => LeftQuietModules + _modules.Length + RightQuietModules;

    /// <summary>Sequências de módulos pretos consecutivos.</summary>
    public IEnumerable<(int Start, int Length)> GetBlackRuns()
    {
        var index = 0;
        while (index < _modules.Length)
        {
            if (!_modules[index])
            {
                index++;
                continue;
            }

            var start = index;
            while (index < _modules.Length && _modules[index])
            {
                index++;
            }

            yield return (start, index - start);
        }
    }
}
