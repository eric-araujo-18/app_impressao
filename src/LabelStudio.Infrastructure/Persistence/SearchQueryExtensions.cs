using Microsoft.EntityFrameworkCore;

namespace LabelStudio.Infrastructure.Persistence;

internal static class SearchQueryExtensions
{
    /// <summary>Mantém apenas os registros que contêm todas as palavras pesquisadas.</summary>
    public static IQueryable<T> MatchingText<T>(this IQueryable<T> query, string? text)
        where T : class
    {
        foreach (var pattern in SearchText.GetLikePatterns(text))
        {
            query = query.Where(entity => EF.Functions.Like(
                EF.Property<string>(entity, LabelStudioDbContext.SearchTextColumn), pattern, SearchText.LikeEscape));
        }

        return query;
    }

    public static void SetSearchText<T>(this DbContext context, T entity, params ReadOnlySpan<string> fields)
        where T : class =>
        context.Entry(entity).Property<string>(LabelStudioDbContext.SearchTextColumn).CurrentValue = SearchText.Join(fields);
}
