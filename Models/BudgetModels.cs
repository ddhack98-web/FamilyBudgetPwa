namespace MonthlyBudgetPwa.Models;

public enum TransactionType
{
    Expense, // 지출
    Income   // 수입
}

public class TransactionItem
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public DateTime Date { get; set; } = DateTime.Today;
    public TransactionType Type { get; set; } = TransactionType.Expense;
    public string Category { get; set; } = "식비";
    public string Title { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public string Memo { get; set; } = string.Empty;
    public string? ReceiptImageDataUrl { get; set; }
    public bool IsOutOfBudget { get; set; } = false;
    public bool IsFixedExpense { get; set; } = false;

    public string YearMonth => Date.ToString("yyyy-MM");
}

public class MonthlyBudgetSetting
{
    public string YearMonth { get; set; } = DateTime.Today.ToString("yyyy-MM");
    public decimal BudgetAmount { get; set; }
}

public class RecurringTemplate
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public TransactionType Type { get; set; } = TransactionType.Expense;
    public string Category { get; set; } = "주거/통신";
    public string Title { get; set; } = string.Empty;
    public decimal Amount { get; set; }
}

public class BudgetAppData
{
    public List<TransactionItem> Transactions { get; set; } = new();
    public List<MonthlyBudgetSetting> MonthlyBudgets { get; set; } = new();
    public List<RecurringTemplate> Templates { get; set; } = new();
    public List<string> ExpenseCategories { get; set; } = new();
    public List<string> IncomeCategories { get; set; } = new();
}

public class MonthlySummaryDto
{
    public string YearMonth { get; set; } = string.Empty;
    public decimal TotalIncome { get; set; }
    public decimal BudgetExpense { get; set; }
    public decimal OutOfBudgetExpense { get; set; }
    public decimal FixedExpense { get; set; }
    public decimal TotalExpense => BudgetExpense + OutOfBudgetExpense + FixedExpense;
    public decimal NetAmount => TotalIncome - TotalExpense;
    public decimal BudgetAmount { get; set; }
    public decimal RemainingBudget => BudgetAmount - BudgetExpense;
    public double UsagePercent => BudgetAmount > 0
        ? Math.Round((double)(BudgetExpense / BudgetAmount) * 100, 1)
        : 0;
}

public class JsOcrResponse
{
    public string CompressedDataUrl { get; set; } = string.Empty;
    public string RawText { get; set; } = string.Empty;
    public string Error { get; set; } = string.Empty;
}

public class ReceiptParseResult
{
    public DateTime? Date { get; set; }
    public string? Title { get; set; }
    public decimal? Amount { get; set; }
    public string? Category { get; set; }
    public string RawText { get; set; } = string.Empty;
}