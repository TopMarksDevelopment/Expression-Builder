namespace TopMarksDevelopment.ExpressionBuilder.Web;

/// <summary>
/// The text of the filter builder, so it can be translated or reworded.
/// </summary>
/// <remarks>
/// These are used by the Razor view and by the script. Set them once, when you register the filter
/// builder, and both pick them up.
/// </remarks>
public sealed class FilterBuilderLabels
{
    /// <summary>Heading of the top level group.</summary>
    public string Conditions { get; set; } = "Conditions";

    /// <summary>
    /// Label of a group of conditions in brackets. The script numbers it by its place among the bracketed groups of the
    /// filter (<c>Group 2</c>), as it is also the name the group's buttons give it.
    /// </summary>
    public string Group { get; set; } = "Group";

    /// <summary>
    /// Heading of a group that filters a collection, after the choice of <see cref="GroupMatchAny"/> or
    /// <see cref="GroupMatchAll"/>. <c>{0}</c> is the name of the collection, with the relationships that lead to
    /// it (<c>Customer › Orders</c>) and, for a collection inside another collection's group, the collections it is
    /// inside (<c>Contacts › Owner › Contacts</c>).
    /// </summary>
    public string CollectionGroup { get; set; } = "of {0} where";

    /// <summary>
    /// Label of the choice between any item and every item of a collection. The script adds the group's name
    /// (<c>How many of the items: Reviews</c>).
    /// </summary>
    public string GroupMatch { get; set; } = "How many of the items";

    /// <summary>Choice for a collection group: it is enough for one item to match.</summary>
    public string GroupMatchAny { get; set; } = "Any item";

    /// <summary>Choice for a collection group: every item must match (an empty collection does).</summary>
    public string GroupMatchAll { get; set; } = "Every item";

    /// <summary>Shown in an empty group.</summary>
    public string EmptyGroup { get; set; } = "Add a condition to this group.";

    /// <summary>
    /// Button that adds a condition to a group. <c>{0}</c> is the group's name, so the buttons of different groups can be
    /// told apart when they are listed by name: <see cref="Conditions"/> for the top level, <see cref="Group"/> and its
    /// number for a group in brackets, and the collection (<c>Reviews</c>) for a collection's group.
    /// </summary>
    public string AddCondition { get; set; } = "Add condition to {0}";

    /// <summary>
    /// Button that adds a group inside a group. <c>{0}</c> is the group's name, as for <see cref="AddCondition"/>.
    /// </summary>
    public string AddGroup { get; set; } = "Add group to {0}";

    /// <summary>Heading of the properties in the list of choices.</summary>
    public string Properties { get; set; } = "Properties";

    /// <summary>Heading of the collections in the list of choices.</summary>
    public string Collections { get; set; } = "Collections";

    /// <summary>
    /// Heading of the relationships (a related object, such as an order's customer) in the list of choices.
    /// </summary>
    public string Relationships { get; set; } = "Relationships";

    /// <summary>
    /// The choice of a relationship itself, to ask whether it is set. <c>{0}</c> is the relationship.
    /// </summary>
    public string RelationshipItself { get; set; } = "{0} itself";

    /// <summary>
    /// Button of a step in the path to a property, which goes back to that step. <c>{0}</c> is the step.
    /// </summary>
    public string PathBack { get; set; } = "Back to {0}";

    /// <summary>Button that removes a condition.</summary>
    public string RemoveCondition { get; set; } = "Remove condition";

    /// <summary>
    /// Button that removes a group. <c>{0}</c> is the group's name, as for <see cref="AddCondition"/>.
    /// </summary>
    public string RemoveGroup { get; set; } = "Remove {0}";

    /// <summary>Joins two conditions where both must match.</summary>
    public string And { get; set; } = "And";

    /// <summary>Joins two conditions where either can match.</summary>
    public string Or { get; set; } = "Or";

    /// <summary>
    /// Label of the connector between an item of a group and the next. <c>{0}</c> is the name of the item it follows:
    /// <see cref="Operation"/> and the condition's number (<c>Condition 3</c>), or a group's name as for
    /// <see cref="AddCondition"/>.
    /// </summary>
    public string Connector { get; set; } = "How {0} connects to the next";

    /// <summary>Label of the property choice.</summary>
    public string Field { get; set; } = "Property";

    /// <summary>Prompt of the property choice.</summary>
    public string FieldPlaceholder { get; set; } = "Choose a property…";

    /// <summary>Label of the condition choice.</summary>
    public string Operation { get; set; } = "Condition";

    /// <summary>Prompt of the condition choice.</summary>
    public string OperationPlaceholder { get; set; } = "Choose a condition…";

    /// <summary>
    /// Label of a value. The script adds the condition's number (<c>Value 3</c>) and, when the condition has several
    /// values, the value's place among them (<c>Value 3.2</c>).
    /// </summary>
    public string Value { get; set; } = "Value";

    /// <summary>Label of the first value of a range.</summary>
    public string ValueFrom { get; set; } = "From";

    /// <summary>Label of the second value of a range.</summary>
    public string ValueTo { get; set; } = "To";

    /// <summary>Button that adds another value.</summary>
    public string AddValue { get; set; } = "Add value";

    /// <summary>Button that removes a value. The script numbers it as it does <see cref="Value"/>.</summary>
    public string RemoveValue { get; set; } = "Remove value";

    /// <summary>Button that shows the advanced options of a condition.</summary>
    public string Options { get; set; } = "Options";

    /// <summary>Label of the match choice.</summary>
    public string Match { get; set; } = "When there are several values, match";

    /// <summary>Match any of the values.</summary>
    public string MatchAny { get; set; } = "any of them";

    /// <summary>Match all of the values.</summary>
    public string MatchAll { get; set; } = "all of them";

    /// <summary>Heading of the manipulators.</summary>
    public string Manipulators { get; set; } =
        "Adjust the text before comparing";

    /// <summary>Remove spaces from both ends.</summary>
    public string Trim { get; set; } = "Trim spaces";

    /// <summary>Make lower case.</summary>
    public string ToLower { get; set; } = "Make lower case";

    /// <summary>Make upper case.</summary>
    public string ToUpper { get; set; } = "Make upper case";

    /// <summary>Replace text.</summary>
    public string Replace { get; set; } = "Replace text";

    /// <summary>Text to find.</summary>
    public string ReplaceFind { get; set; } = "Find";

    /// <summary>Text to replace it with.</summary>
    public string ReplaceWith { get; set; } = "Replace with";

    /// <summary>
    /// Heading of the built-in operations and manipulators, shown when custom ones are offered too.
    /// </summary>
    public string StandardGroup { get; set; } = "Standard";

    /// <summary>
    /// Heading of custom operations and manipulators that were not given a group of their own.
    /// </summary>
    public string CustomGroup { get; set; } = "Custom";

    /// <summary>The <c>true</c> choice.</summary>
    public string Yes { get; set; } = "Yes";

    /// <summary>The <c>false</c> choice.</summary>
    public string No { get; set; } = "No";

    /// <summary>Shown when there are no conditions.</summary>
    public string SummaryEmpty { get; set; } =
        "No conditions, so everything matches.";

    /// <summary>Shown when some conditions are incomplete.</summary>
    public string Incomplete { get; set; } = "Some conditions are incomplete.";

    /// <summary>Shown beside a field that needs a value.</summary>
    public string Required { get; set; } = "Required";

    /// <summary>Shown while the page's script has not started.</summary>
    public string NeedsScript { get; set; } =
        "The filter builder needs JavaScript to be turned on.";
}
