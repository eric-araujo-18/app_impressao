namespace LabelStudio.Application.Interfaces.Storage;

/// <summary>Usuário do Windows: é o nome anotado nos registros enquanto a loja não tem usuários próprios.</summary>
public sealed record CurrentUser(string Name);
