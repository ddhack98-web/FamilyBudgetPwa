namespace MonthlyBudgetPwa.Models;

public enum TransactionType
{
    Expense, // 지출
    Income   // 수입
}

public enum BudgetPeriodMode
{
    CalendarMonth = 0, // 1일 ~ 말일 (기존 방식)
    PaydayCycle = 1    // 급여일 기준 주기 (예: 12/25 ~ 1/24)
}

public class BudgetPeriodSettings
{
    public BudgetPeriodMode Mode { get; set; } = BudgetPeriodMode.CalendarMonth;

    /// <summary>급여일(1~31). 2월 등 짧은 달은 말일로 자동 보정됩니다.</summary>
    public int PaydayDay { get; set; } = 25;

    /// <summary>true: 다음 급여일 전날까지(12/25~1/24), false: 당일까지(12/25~1/25)</summary>
    public bool ExcludeNextPayday { get; set; } = true;
}

public class BudgetPeriodRange
{
    public string PeriodKey { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
    public string ShortLabel { get; set; } = string.Empty;
    public DateTime StartDate { get; set; }
    public DateTime EndDate { get; set; }

    public int TotalDays => (EndDate.Date - StartDate.Date).Days + 1;

    public bool Contains(DateTime date)
    {
        var d = date.Date;
        return d >= StartDate.Date && d <= EndDate.Date;
    }

    public int RemainingDaysFrom(DateTime today)
    {
        var t = today.Date;
        if (t > EndDate.Date) return 0;
        if (t < StartDate.Date) return TotalDays;
        return (EndDate.Date - t).Days + 1;
    }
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
    public BudgetPeriodSettings PeriodSettings { get; set; } = new();
}

public class MonthlySummaryDto
{
    public string PeriodKey { get; set; } = string.Empty;
    public string YearMonth { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
    public string ShortLabel { get; set; } = string.Empty;
    public DateTime StartDate { get; set; }
    public DateTime EndDate { get; set; }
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