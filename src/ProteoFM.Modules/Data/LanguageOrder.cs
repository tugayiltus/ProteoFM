using System.Linq.Expressions;
using System.Reflection;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Data;

/// <summary>Sorts names the way the language of the reader does. PostgreSQL has one collation for each language.</summary>
internal static class LanguageOrder
{
    private static readonly MethodInfo Collate =
        ((MethodCallExpression)((Expression<Func<string, string>>)(text =>
            EF.Functions.Collate(text, "C"))).Body).Method;

    private static readonly MemberExpression Functions =
        Expression.Property(null, typeof(EF), nameof(EF.Functions));

    public static IOrderedQueryable<T> OrderByText<T>(
        this IQueryable<T> rows, Expression<Func<T, string?>> text, string language) =>
        rows.OrderBy(InLanguage(text, language));

    public static IOrderedQueryable<T> ThenByText<T>(
        this IOrderedQueryable<T> rows, Expression<Func<T, string?>> text, string language) =>
        rows.ThenBy(InLanguage(text, language));

    /// <summary>The name of a collation cannot be a parameter of a query, so it comes from the fixed list only.</summary>
    private static Expression<Func<T, string?>> InLanguage<T>(Expression<Func<T, string?>> text, string language) =>
        Expression.Lambda<Func<T, string?>>(
            Expression.Call(
                Collate, Functions, text.Body, Expression.Constant($"{Languages.Choose(language)}-x-icu")),
            text.Parameters);
}
