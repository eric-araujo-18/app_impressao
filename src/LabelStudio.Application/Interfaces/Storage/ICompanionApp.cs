namespace LabelStudio.Application.Interfaces.Storage;

/// <summary>Qual dos aplicativos da solução está em execução.</summary>
public sealed record AppIdentity(string Name);

/// <summary>O outro aplicativo que usa os mesmos dados: o StockManager para o LabelStudio, e vice-versa.</summary>
public interface ICompanionApp
{
    string Name { get; }

    /// <summary>Verdadeiro quando ele está aberto com esta mesma pasta de dados.</summary>
    bool IsOpen { get; }

    /// <summary>Verdadeiro quando ele está aberto ou o executável dele foi encontrado.</summary>
    bool IsInstalled { get; }

    /// <summary>Traz a janela dele para a frente, abrindo-o se for preciso.</summary>
    /// <returns>Falso quando ele não está instalado.</returns>
    bool Open();
}
