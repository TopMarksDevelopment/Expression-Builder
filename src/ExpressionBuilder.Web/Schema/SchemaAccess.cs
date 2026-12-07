namespace TopMarksDevelopment.ExpressionBuilder.Web;

using System.Reflection;

/// <summary>
/// What one user may see when a schema is built for them. Whatever it does not allow is left out of the schema, so
/// it can't be filtered on (or, in a report, shown or sorted by) and can't be told apart from what does not exist.
/// </summary>
/// <param name="type">Whether a class may be seen at all; a class that may not is never led to</param>
/// <param name="property">Whether a property may be seen, given the class it was reached on</param>
sealed class SchemaAccess(
    Func<Type, bool> type,
    Func<Type, PropertyInfo, bool> property
)
{
    public bool AllowsType(Type t) => type(t);

    public bool AllowsProperty(Type reachedOn, PropertyInfo p) =>
        property(reachedOn, p);
}
