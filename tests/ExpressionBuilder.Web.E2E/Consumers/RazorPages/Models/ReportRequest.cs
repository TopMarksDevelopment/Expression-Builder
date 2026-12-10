namespace Consumer.Models;

using TopMarksDevelopment.ExpressionBuilder.Web;

public class ReportRequest
{
    public ReportBuilderModel Report { get; set; } = new();

    public List<object>? Rows { get; set; }
}
