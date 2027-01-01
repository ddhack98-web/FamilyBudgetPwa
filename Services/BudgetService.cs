using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.JSInterop;
using MiniExcelLibs;
using MonthlyBudgetPwa.Models;

namespace MonthlyBudgetPwa.Services;

public class BudgetService
{
    private const string StorageKey = "family_budget_pwa_data_v1";
    private readonly IJSRuntime _js;
    private BudgetAppData _data = new();
    private bool _isLoaded = false;

    public static readonly List<string> DefaultExpenseCategories = new()
    {
        "식비", "카페/간식", "교통/차량", "생활/마트", "주거/통신", "쇼핑/의류", "의료/건강", "문화/여가", "기타"
    };

    public static readonly List<string> DefaultIncomeCategories = new()
    {
        "급여", "부수입", "용돈", "금융/배당", "기타수입"
    };

    public BudgetService(IJSRuntime js)
    {
        _js = js;
    }

    public async Task<BudgetAppData> GetDataAsync()
    {
        if (!_isLoaded)
        {
            var json = await _js.InvokeAsync<string?>("appHelpers.loadFromLocalStorage", StorageKey);
            if (!string.IsNullOrWhiteSpace(json))
            {
                try
                {
                    _data = JsonSerializer.Deserialize<BudgetAppData>(json) ?? new BudgetAppData();
                }
                catch
                {
                    _data = new BudgetAppData();
                }
            }

            EnsureDefaults();
            _isLoaded = true;
        }
        return _data;
    }

    private void EnsureDefaults()
    {
        _data.Transactions ??= new List<TransactionItem>();
        _data.MonthlyBudgets ??= new List<MonthlyBudgetSetting>();
        _data.Templates ??= new List<RecurringTemplate>();
        _data.PeriodSettings ??= new BudgetPeriodSettings();
        _data.PeriodSettings.PaydayDay = Math.Clamp(_data.PeriodSettings.PaydayDay, 1, 31);

        if (_data.ExpenseCategories == null || _data.ExpenseCategories.Count == 0)
        {
            _data.ExpenseCategories = new List<string>(DefaultExpenseCategories);
        }
        if (_data.IncomeCategories == null || _data.IncomeCategories.Count == 0)
        {
            _data.IncomeCategories = new List<string>(DefaultIncomeCategories);
        }
    }

    public async Task SaveDataAsync()
    {
        EnsureDefaults();
        var json = JsonSerializer.Serialize(_data);
        await _js.InvokeVoidAsync("appHelpers.saveToLocalStorage", StorageKey, json);
    }

    public BudgetPeriodSettings GetPeriodSettings()
    {
        EnsureDefaults();
        return _data.PeriodSettings;
    }

    public async Task SavePeriodSettingsAsync(BudgetPeriodSettings settings)
    {
        await GetDataAsync();
        _data.PeriodSettings = new BudgetPeriodSettings
        {
            Mode = settings.Mode,
            PaydayDay = Math.Clamp(settings.PaydayDay, 1, 31),
            ExcludeNextPayday = settings.ExcludeNextPayday
        };
        await SaveDataAsync();
    }

    public BudgetPeriodRange GetPeriodRange(DateTime anchorDate, BudgetPeriodSettings? settings = null)
    {
        settings ??= GetPeriodSettings();
        var d = anchorDate.Date;

        if (settings.Mode == BudgetPeriodMode.CalendarMonth)
        {
            var start = new DateTime(d.Year, d.Month, 1);
            var end = start.AddMonths(1).AddDays(-1);
            return new BudgetPeriodRange
            {
                PeriodKey = start.ToString("yyyy-MM"),
                Label = $"{start:yyyy}년 {start:M}월",
                ShortLabel = $"{start:MM}월",
                StartDate = start,
                EndDate = end
            };
        }

        int day = Math.Clamp(settings.PaydayDay, 1, 31);
        var thisMonthPayday = CreateClampedDate(d.Year, d.Month, day);

        DateTime startDate;
        DateTime nextPayday;

        if (d >= thisMonthPayday)
        {
            startDate = thisMonthPayday;
            var nextMonth = startDate.AddMonths(1);
            nextPayday = CreateClampedDate(nextMonth.Year, nextMonth.Month, day);
        }
        else
        {
            var prevMonth = d.AddMonths(-1);
            startDate = CreateClampedDate(prevMonth.Year, prevMonth.Month, day);
            nextPayday = thisMonthPayday;
        }

        var endDate = settings.ExcludeNextPayday ? nextPayday.AddDays(-1) : nextPayday;

        return new BudgetPeriodRange
        {
            PeriodKey = startDate.ToString("yyyy-MM-dd"),
            Label = $"{startDate:yyyy.MM.dd} ~ {endDate:yyyy.MM.dd}",
            ShortLabel = $"{startDate:M/d}~{endDate:M/d}",
            StartDate = startDate,
            EndDate = endDate
        };
    }

    public DateTime ShiftPeriodAnchor(BudgetPeriodRange current, int offset, BudgetPeriodSettings? settings = null)
    {
        settings ??= GetPeriodSettings();
        if (settings.Mode == BudgetPeriodMode.CalendarMonth)
        {
            return new DateTime(current.StartDate.Year, current.StartDate.Month, 1).AddMonths(offset);
        }

        int day = Math.Clamp(settings.PaydayDay, 1, 31);
        var shiftedMonth = current.StartDate.AddMonths(offset);
        return CreateClampedDate(shiftedMonth.Year, shiftedMonth.Month, day);
    }

    private static DateTime CreateClampedDate(int year, int month, int day)
    {
        int clamped = Math.Min(day, DateTime.DaysInMonth(year, month));
        return new DateTime(year, month, clamped);
    }

    public async Task<bool> AddCategoryAsync(TransactionType type, string categoryName)
    {
        await GetDataAsync();
        var trimmed = categoryName.Trim();
        if (string.IsNullOrEmpty(trimmed)) return false;

        var list = type == TransactionType.Expense ? _data.ExpenseCategories : _data.IncomeCategories;
        if (list.Contains(trimmed)) return false;

        list.Add(trimmed);
        await SaveDataAsync();
        return true;
    }

    public async Task<bool> DeleteCategoryAsync(TransactionType type, string categoryName)
    {
        await GetDataAsync();
        var list = type == TransactionType.Expense ? _data.ExpenseCategories : _data.IncomeCategories;
        if (list.Count <= 1) return false;

        var removed = list.Remove(categoryName);
        if (removed) await SaveDataAsync();
        return removed;
    }

    public async Task MoveCategoryAsync(TransactionType type, int index, int direction)
    {
        await GetDataAsync();
        var list = type == TransactionType.Expense ? _data.ExpenseCategories : _data.IncomeCategories;
        var targetIndex = index + direction;

        if (index < 0 || index >= list.Count || targetIndex < 0 || targetIndex >= list.Count)
            return;

        (list[index], list[targetIndex]) = (list[targetIndex], list[index]);
        await SaveDataAsync();
    }

    public async Task AddTransactionAsync(TransactionItem item)
    {
        await GetDataAsync();
        if (item.Type == TransactionType.Income)
        {
            item.IsOutOfBudget = false;
            item.IsFixedExpense = false;
        }
        else if (item.IsFixedExpense)
        {
            item.IsOutOfBudget = false;
        }
        _data.Transactions.Add(item);
        await SaveDataAsync();
    }

    public async Task UpdateTransactionAsync(TransactionItem updated)
    {
        await GetDataAsync();
        var existing = _data.Transactions.FirstOrDefault(t => t.Id == updated.Id);
        if (existing != null)
        {
            existing.Date = updated.Date;
            existing.Type = updated.Type;
            existing.Category = updated.Category;
            existing.Title = updated.Title;
            existing.Amount = updated.Amount;
            existing.Memo = updated.Memo;
            existing.ReceiptImageDataUrl = updated.ReceiptImageDataUrl;

            if (updated.Type == TransactionType.Income)
            {
                existing.IsOutOfBudget = false;
                existing.IsFixedExpense = false;
            }
            else
            {
                existing.IsFixedExpense = updated.IsFixedExpense;
                existing.IsOutOfBudget = !updated.IsFixedExpense && updated.IsOutOfBudget;
            }
            await SaveDataAsync();
        }
    }

    public async Task DeleteTransactionAsync(string id)
    {
        await GetDataAsync();
        _data.Transactions.RemoveAll(t => t.Id == id);
        await SaveDataAsync();
    }

    public int GetReceiptImageCount()
    {
        return _data.Transactions.Count(t => !string.IsNullOrEmpty(t.ReceiptImageDataUrl));
    }

    public long GetReceiptImageTotalBytes()
    {
        return _data.Transactions
            .Where(t => !string.IsNullOrEmpty(t.ReceiptImageDataUrl))
            .Sum(t => (long)t.ReceiptImageDataUrl!.Length);
    }

    public async Task<int> ClearAllReceiptImagesAsync()
    {
        await GetDataAsync();
        int cleared = 0;
        foreach (var tx in _data.Transactions)
        {
            if (!string.IsNullOrEmpty(tx.ReceiptImageDataUrl))
            {
                tx.ReceiptImageDataUrl = null;
                cleared++;
            }
        }
        if (cleared > 0)
        {
            await SaveDataAsync();
        }
        return cleared;
    }

    public ReceiptParseResult ParseReceiptText(string rawText)
    {
        var result = new ReceiptParseResult { RawText = rawText ?? string.Empty };
        if (string.IsNullOrWhiteSpace(rawText)) return result;

        var lines = rawText
            .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(l => l.Trim())
            .Where(l => !string.IsNullOrWhiteSpace(l))
            .ToList();

        foreach (var line in lines)
        {
            var m4 = Regex.Match(line, @"(20\d{2})\s*[-./년]\s*(0?[1-9]|1[0-2])\s*[-./월]\s*(0?[1-9]|[12]\d|3[01])");
            if (m4.Success &&
                int.TryParse(m4.Groups[1].Value, out int y4) &&
                int.TryParse(m4.Groups[2].Value, out int mo4) &&
                int.TryParse(m4.Groups[3].Value, out int d4))
            {
                try
                {
                    var dt = new DateTime(y4, mo4, d4);
                    if (dt.Year >= 2020 && dt <= DateTime.Today.AddDays(2))
                    {
                        result.Date = dt;
                        break;
                    }
                }
                catch { }
            }

            var m2 = Regex.Match(line, @"(?<!\d)(2[0-9])\s*[-./]\s*(0?[1-9]|1[0-2])\s*[-./]\s*(0?[1-9]|[12]\d|3[01])(?!\d)");
            if (m2.Success &&
                int.TryParse(m2.Groups[1].Value, out int y2) &&
                int.TryParse(m2.Groups[2].Value, out int mo2) &&
                int.TryParse(m2.Groups[3].Value, out int d2))
            {
                try
                {
                    var dt = new DateTime(2000 + y2, mo2, d2);
                    if (dt.Year >= 2020 && dt <= DateTime.Today.AddDays(2))
                    {
                        result.Date = dt;
                        break;
                    }
                }
                catch { }
            }
        }

        string[] totalKeywords = { "합계", "합 계", "결제금액", "결제 금액", "승인금액", "승인 금액", "총액", "총 액", "총결제", "받을금액", "청구금액", "판매금액" };
        decimal bestKeywordAmount = 0m;

        for (int i = 0; i < lines.Count; i++)
        {
            var lineNoSpace = lines[i].Replace(" ", "");
            if (totalKeywords.Any(k => lineNoSpace.Contains(k.Replace(" ", ""))))
            {
                var candidates = ExtractCurrencyNumbers(lines[i]);
                if (candidates.Count == 0 && i + 1 < lines.Count)
                {
                    candidates = ExtractCurrencyNumbers(lines[i + 1]);
                }
                if (candidates.Count > 0)
                {
                    var maxInLine = candidates.Max();
                    if (maxInLine > bestKeywordAmount)
                    {
                        bestKeywordAmount = maxInLine;
                    }
                }
            }
        }

        if (bestKeywordAmount > 0)
        {
            result.Amount = bestKeywordAmount;
        }
        else
        {
            string[] excludeWords = { "사업자", "등록번호", "승인번호", "가맹점번호", "카드번호", "TEL", "전화", "팩스", "FAX", "포인트", "마일리지" };
            var allCandidates = new List<decimal>();
            foreach (var line in lines)
            {
                if (excludeWords.Any(w => line.Contains(w, StringComparison.OrdinalIgnoreCase)))
                    continue;
                allCandidates.AddRange(ExtractCurrencyNumbers(line));
            }
            if (allCandidates.Count > 0)
            {
                result.Amount = allCandidates.Max();
            }
        }

        string[] merchantLabels = { "가맹점명", "가맹점", "상호명", "상호", "매장명", "주문매장", "판매자" };
        foreach (var line in lines)
        {
            foreach (var label in merchantLabels)
            {
                var idx = line.IndexOf(label, StringComparison.Ordinal);
                if (idx >= 0)
                {
                    var after = line.Substring(idx + label.Length).Trim(' ', ':', '：', ']', ')', '-');
                    if (after.Length >= 2)
                    {
                        result.Title = after;
                        break;
                    }
                }
            }
            if (!string.IsNullOrEmpty(result.Title)) break;
        }

        if (string.IsNullOrEmpty(result.Title))
        {
            string[] skipPrefixes = { "영수증", "[영수증]", "고객용", "신용카드", "매출전표", "체크카드", "현금영수증", "거래명세", "주문서", "정상승인", "일시불", "사업자", "대표", "주소", "TEL", "전화" };
            foreach (var line in lines.Take(6))
            {
                var cleaned = line.Trim(' ', '*', '=', '-', '[', ']');
                if (cleaned.Length < 2 || cleaned.Length > 28) continue;
                if (skipPrefixes.Any(p => cleaned.StartsWith(p, StringComparison.OrdinalIgnoreCase))) continue;
                if (Regex.IsMatch(cleaned, @"^[\d\s\-./:()]+$")) continue;

                result.Title = cleaned;
                break;
            }
        }

        result.Category = GuessExpenseCategory($"{result.Title} {rawText}");

        return result;
    }

    private static List<decimal> ExtractCurrencyNumbers(string text)
    {
        var list = new List<decimal>();
        var sanitized = Regex.Replace(text, @"\d+-\d+(?:-\d+)*", " ");

        var matches = Regex.Matches(sanitized, @"(?<!\d)(\d{1,3}(?:,\d{3})+|\d{3,8})(?=\s*원|\s*$|\s)");
        foreach (Match m in matches)
        {
            var digits = m.Groups[1].Value.Replace(",", "");
            if (decimal.TryParse(digits, out decimal val) && val >= 100 && val < 50_000_000)
            {
                list.Add(val);
            }
        }
        return list;
    }

    private string GuessExpenseCategory(string combinedText)
    {
        var text = combinedText.ToLowerInvariant();

        var keywordRules = new (string TargetHint, string[] Keywords)[]
        {
            ("카페", new[] { "스타벅스", "투썸", "메가커피", "메가엠지씨", "컴포즈", "빽다방", "이디야", "폴바셋", "할리스", "파리바게뜨", "뚜레쥬르", "카페", "커피", "베이커리", "디저트", "빙수" }),
            ("식비", new[] { "식당", "음식", "반점", "국밥", "김밥", "치킨", "피자", "버거", "맥도날드", "롯데리아", "버거킹", "맘스터치", "서브웨이", "배달의민족", "배민", "요기요", "쿠팡이츠", "초밥", "라멘", "분식", "한식", "고기", "삼겹살", "식사" }),
            ("교통", new[] { "주유", "충전", "칼텍스", "sk에너지", "에스오일", "s-oil", "오일뱅크", "하이패스", "코레일", "ktx", "srt", "택시", "카카오t", "버스", "지하철", "주차", "정비", "세차" }),
            ("생활", new[] { "이마트", "홈플러스", "롯데마트", "코스트코", "트레이더스", "다이소", "올리브영", "gs25", "cu", "세븐일레븐", "이마트24", "편의점", "마트", "슈퍼", "쿠팡" }),
            ("주거", new[] { "skt", "kt", "유플러스", "통신", "관리비", "도시가스", "전기요금", "수도요금", "인터넷" }),
            ("의료", new[] { "병원", "의원", "내과", "치과", "안과", "피부과", "정형외과", "한의원", "약국", "건강검진" }),
            ("쇼핑", new[] { "무신사", "유니클로", "자라", "나이키", "아디다스", "백화점", "아울렛", "의류", "패션" }),
            ("문화", new[] { "cgv", "롯데시네마", "메가박스", "영화", "교보문고", "영풍문고", "알라딘", "예스24", "서점", "넷플릭스", "유튜브", "공연", "전시" })
        };

        foreach (var rule in keywordRules)
        {
            if (rule.Keywords.Any(k => text.Contains(k)))
            {
                var matchedCat = _data.ExpenseCategories.FirstOrDefault(c => c.Contains(rule.TargetHint));
                if (matchedCat != null) return matchedCat;
            }
        }

        return _data.ExpenseCategories.FirstOrDefault() ?? "식비";
    }

    public async Task SetPeriodBudgetAsync(BudgetPeriodRange period, decimal amount)
    {
        await GetDataAsync();
        var keysToMatch = new HashSet<string> { period.PeriodKey };
        if (GetPeriodSettings().Mode == BudgetPeriodMode.CalendarMonth)
        {
            keysToMatch.Add(period.StartDate.ToString("yyyy-MM"));
        }

        var existing = _data.MonthlyBudgets.FirstOrDefault(b => keysToMatch.Contains(b.YearMonth));
        if (existing != null)
        {
            existing.YearMonth = period.PeriodKey;
            existing.BudgetAmount = amount;
        }
        else
        {
            _data.MonthlyBudgets.Add(new MonthlyBudgetSetting
            {
                YearMonth = period.PeriodKey,
                BudgetAmount = amount
            });
        }
        await SaveDataAsync();
    }

    public decimal GetPeriodBudgetAmount(BudgetPeriodRange period)
    {
        var direct = _data.MonthlyBudgets.FirstOrDefault(b => b.YearMonth == period.PeriodKey);
        if (direct != null) return direct.BudgetAmount;

        if (GetPeriodSettings().Mode == BudgetPeriodMode.CalendarMonth)
        {
            var ym = period.StartDate.ToString("yyyy-MM");
            return _data.MonthlyBudgets.FirstOrDefault(b => b.YearMonth == ym)?.BudgetAmount ?? 0m;
        }

        return 0m;
    }

    public async Task SetMonthlyBudgetAsync(string yearMonth, decimal amount)
    {
        await GetDataAsync();
        var existing = _data.MonthlyBudgets.FirstOrDefault(b => b.YearMonth == yearMonth);
        if (existing != null)
        {
            existing.BudgetAmount = amount;
        }
        else
        {
            _data.MonthlyBudgets.Add(new MonthlyBudgetSetting
            {
                YearMonth = yearMonth,
                BudgetAmount = amount
            });
        }
        await SaveDataAsync();
    }

    public decimal GetMonthlyBudgetAmount(string yearMonth)
    {
        return _data.MonthlyBudgets.FirstOrDefault(b => b.YearMonth == yearMonth)?.BudgetAmount ?? 0m;
    }

    public async Task AddTemplateAsync(RecurringTemplate template)
    {
        await GetDataAsync();
        _data.Templates.Add(template);
        await SaveDataAsync();
    }

    public async Task DeleteTemplateAsync(string id)
    {
        await GetDataAsync();
        _data.Templates.RemoveAll(t => t.Id == id);
        await SaveDataAsync();
    }

    public async Task<int> ApplyTemplatesToPeriodAsync(BudgetPeriodRange period)
    {
        await GetDataAsync();
        if (_data.Templates.Count == 0) return 0;

        var targetDate = period.StartDate;
        foreach (var tpl in _data.Templates)
        {
            _data.Transactions.Add(new TransactionItem
            {
                Date = targetDate,
                Type = tpl.Type,
                Category = tpl.Category,
                Title = tpl.Title,
                Amount = tpl.Amount,
                IsFixedExpense = tpl.Type == TransactionType.Expense,
                Memo = "고정 내역 일괄 등록"
            });
        }

        await SaveDataAsync();
        return _data.Templates.Count;
    }

    public MonthlySummaryDto BuildPeriodSummary(BudgetPeriodRange period)
    {
        var items = _data.Transactions.Where(t => period.Contains(t.Date)).ToList();
        return new MonthlySummaryDto
        {
            PeriodKey = period.PeriodKey,
            YearMonth = period.PeriodKey,
            Label = period.Label,
            ShortLabel = period.ShortLabel,
            StartDate = period.StartDate,
            EndDate = period.EndDate,
            TotalIncome = items.Where(t => t.Type == TransactionType.Income).Sum(t => t.Amount),
            BudgetExpense = items.Where(t => t.Type == TransactionType.Expense && !t.IsOutOfBudget && !t.IsFixedExpense).Sum(t => t.Amount),
            OutOfBudgetExpense = items.Where(t => t.Type == TransactionType.Expense && t.IsOutOfBudget).Sum(t => t.Amount),
            FixedExpense = items.Where(t => t.Type == TransactionType.Expense && t.IsFixedExpense).Sum(t => t.Amount),
            BudgetAmount = GetPeriodBudgetAmount(period)
        };
    }

    public List<MonthlySummaryDto> GetRecentPeriodSummaries(BudgetPeriodRange currentPeriod, int count = 6)
    {
        var settings = GetPeriodSettings();
        var periodMap = new Dictionary<string, BudgetPeriodRange>();

        // 현재 선택된 기간은 항상 포함
        periodMap[currentPeriod.PeriodKey] = currentPeriod;

        // 입력된 거래가 있는 기간만 수집
        foreach (var tx in _data.Transactions)
        {
            var range = GetPeriodRange(tx.Date, settings);
            periodMap.TryAdd(range.PeriodKey, range);
        }

        // 예산이 설정된 기간도 포함 (단, 0원 예산만 있는 항목을 빼고 싶으면 .Where(b => b.BudgetAmount > 0) 추가)
        foreach (var budget in _data.MonthlyBudgets.Where(b => b.BudgetAmount > 0))
        {
            if (DateTime.TryParse(budget.YearMonth, out var parsedDate))
            {
                var range = GetPeriodRange(parsedDate, settings);
                periodMap.TryAdd(range.PeriodKey, range);
            }
        }

        return periodMap.Values
            .OrderByDescending(p => p.StartDate)
            .Take(count)
            .Select(BuildPeriodSummary)
            .ToList();
    }

    public List<MonthlySummaryDto> GetMonthlySummaries()
    {
        var allMonths = _data.Transactions.Select(t => t.YearMonth)
            .Union(_data.MonthlyBudgets.Select(b => b.YearMonth))
            .Distinct()
            .OrderByDescending(m => m)
            .ToList();

        var result = new List<MonthlySummaryDto>();
        foreach (var ym in allMonths)
        {
            var monthItems = _data.Transactions.Where(t => t.YearMonth == ym).ToList();
            result.Add(new MonthlySummaryDto
            {
                PeriodKey = ym,
                YearMonth = ym,
                Label = ym,
                ShortLabel = ym.Length >= 7 ? ym[5..] + "월" : ym,
                TotalIncome = monthItems.Where(t => t.Type == TransactionType.Income).Sum(t => t.Amount),
                BudgetExpense = monthItems.Where(t => t.Type == TransactionType.Expense && !t.IsOutOfBudget && !t.IsFixedExpense).Sum(t => t.Amount),
                OutOfBudgetExpense = monthItems.Where(t => t.Type == TransactionType.Expense && t.IsOutOfBudget).Sum(t => t.Amount),
                FixedExpense = monthItems.Where(t => t.Type == TransactionType.Expense && t.IsFixedExpense).Sum(t => t.Amount),
                BudgetAmount = GetMonthlyBudgetAmount(ym)
            });
        }
        return result;
    }

    public async Task ExportExcelAsync()
    {
        await GetDataAsync();
        var settings = GetPeriodSettings();

        var detailRows = _data.Transactions
            .OrderByDescending(t => t.Date)
            .Select(t =>
            {
                var period = GetPeriodRange(t.Date, settings);
                return new
                {
                    날짜 = t.Date.ToString("yyyy-MM-dd"),
                    정산주기 = period.Label,
                    년월 = t.YearMonth,
                    구분 = t.Type == TransactionType.Income ? "수입" : "지출",
                    예산구분 = t.Type == TransactionType.Income ? "-" : (t.IsFixedExpense ? "고정지출" : (t.IsOutOfBudget ? "예산외" : "예산내")),
                    카테고리 = t.Category,
                    내역 = t.Title,
                    금액 = t.Amount,
                    영수증첨부 = !string.IsNullOrEmpty(t.ReceiptImageDataUrl) ? "O" : "",
                    메모 = t.Memo
                };
            }).ToList();

        var summaryRows = GetMonthlySummaries()
            .OrderBy(s => s.YearMonth)
            .Select(s => new
            {
                년월 = s.YearMonth,
                설정예산 = s.BudgetAmount,
                총수입 = s.TotalIncome,
                예산내지출 = s.BudgetExpense,
                예산외지출 = s.OutOfBudgetExpense,
                고정지출 = s.FixedExpense,
                총지출 = s.TotalExpense,
                남은예산 = s.RemainingBudget,
                순수익 = s.NetAmount,
                예산소진율_퍼센트 = s.UsagePercent
            }).ToList();

        var sheets = new Dictionary<string, object>
        {
            ["전체내역"] = detailRows,
            ["월별요약"] = summaryRows
        };

        using var ms = new MemoryStream();
        await ms.SaveAsAsync(sheets);
        var bytes = ms.ToArray();

        var fileName = $"가계부_백업_{DateTime.Now:yyyyMMdd_HHmm}.xlsx";
        await _js.InvokeVoidAsync(
            "appHelpers.downloadFileFromBytes",
            fileName,
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            bytes);
    }

    public async Task ExportJsonAsync()
    {
        await GetDataAsync();
        var options = new JsonSerializerOptions { WriteIndented = true };
        var json = JsonSerializer.Serialize(_data, options);
        var fileName = $"가계부_데이터_{DateTime.Now:yyyyMMdd_HHmm}.json";

        await _js.InvokeVoidAsync(
            "appHelpers.downloadTextFile",
            fileName,
            "application/json;charset=utf-8",
            json);
    }

    public async Task<string> ImportJsonAsync(string jsonContent, bool overwrite)
    {
        var imported = JsonSerializer.Deserialize<BudgetAppData>(jsonContent);
        if (imported == null)
        {
            throw new InvalidOperationException("올바른 가계부 JSON 형식이 아닙니다.");
        }

        await GetDataAsync();

        if (overwrite)
        {
            _data = imported;
            EnsureDefaults();
        }
        else
        {
            var existingIds = _data.Transactions.Select(t => t.Id).ToHashSet();
            foreach (var item in imported.Transactions.Where(t => !existingIds.Contains(t.Id)))
            {
                _data.Transactions.Add(item);
            }
            foreach (var b in imported.MonthlyBudgets)
            {
                if (!_data.MonthlyBudgets.Any(x => x.YearMonth == b.YearMonth))
                {
                    _data.MonthlyBudgets.Add(b);
                }
            }
            var existingTplIds = _data.Templates.Select(t => t.Id).ToHashSet();
            foreach (var tpl in imported.Templates.Where(t => !existingTplIds.Contains(t.Id)))
            {
                _data.Templates.Add(tpl);
            }
            if (imported.ExpenseCategories != null)
            {
                foreach (var c in imported.ExpenseCategories.Where(c => !_data.ExpenseCategories.Contains(c)))
                {
                    _data.ExpenseCategories.Add(c);
                }
            }
            if (imported.IncomeCategories != null)
            {
                foreach (var c in imported.IncomeCategories.Where(c => !_data.IncomeCategories.Contains(c)))
                {
                    _data.IncomeCategories.Add(c);
                }
            }
        }

        await SaveDataAsync();
        return overwrite
            ? $"전체 복원 완료 (내역 {_data.Transactions.Count}건)"
            : $"병합 복원 완료 (총 내역 {_data.Transactions.Count}건)";
    }
}