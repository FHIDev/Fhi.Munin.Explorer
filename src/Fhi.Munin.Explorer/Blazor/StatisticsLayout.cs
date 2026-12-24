namespace Fhi.Munin.Explorer.Blazor;

/// <summary>Which shape <see cref="StatisticsBlock.For"/> draws a variable's statistics in.</summary>
internal enum StatisticsLayout
{
    /// <summary>
    /// The rows as a table, an accumulated set's newest only, each with its frequency table or the reason it is withheld:
    /// the whole-variable view.
    /// </summary>
    Table,

    /// <summary>
    /// The newest statistic as a coverage line, frequency bars and figures: the row drawer's Data tab.
    /// </summary>
    Drawer,
}
