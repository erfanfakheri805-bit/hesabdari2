using AccountingERP.Domain.Accounts;

namespace AccountingERP.Application.Companies;

/// <summary>
/// One account of a chart template. A group has no parent and carries the nature; general and subsidiary
/// accounts name their parent by code (parents always come first) and inherit the nature.
/// </summary>
public sealed record ChartTemplateAccount(
    string Code,
    string Title,
    string? ParentCode = null,
    AccountNature? Nature = null,
    bool RequiresDetail = false,
    BalanceSide? NormalBalance = null);

public static class ChartTemplates
{
    /// <summary>A standard 3-level chart (گروه ۱ رقمی، کل ۲ رقمی، معین ۴ رقمی) for trading and service businesses.</summary>
    public static IReadOnlyList<ChartTemplateAccount> SmallBusiness { get; } = BuildSmallBusiness();

    /// <summary>Accounts added after the first release; existing companies get them at start-up (see CommerceSetupService).</summary>
    public static IReadOnlyList<string> CommerceCodes { get; } = new[] { "1204", "6203", "7209", "7210" };

    private static IReadOnlyList<ChartTemplateAccount> BuildSmallBusiness()
    {
        var list = new List<ChartTemplateAccount>();

        void Group(string code, string title, AccountNature nature) =>
            list.Add(new ChartTemplateAccount(code, title, null, nature));

        void General(string code, string title, string parent) =>
            list.Add(new ChartTemplateAccount(code, title, parent));

        void Sub(string code, string title, string parent, bool requiresDetail = false, BalanceSide? normal = null) =>
            list.Add(new ChartTemplateAccount(code, title, parent, null, requiresDetail, normal));

        Group("1", "دارایی\u200Cهای جاری", AccountNature.Asset);
        General("11", "موجودی نقد و بانک", "1");
        Sub("1101", "صندوق", "11");
        Sub("1102", "بانک", "11");
        Sub("1103", "تنخواه\u200Cگردان", "11");
        General("12", "حساب\u200Cها و اسناد دریافتنی", "1");
        Sub("1201", "حساب\u200Cهای دریافتنی تجاری", "12", requiresDetail: true);
        Sub("1202", "اسناد دریافتنی (چک\u200Cهای دریافتی)", "12");
        Sub("1203", "سایر حساب\u200Cهای دریافتنی", "12", requiresDetail: true);
        Sub("1204", "اسناد دریافتنی در جریان وصول (نزد بانک)", "12");
        General("13", "موجودی مواد و کالا", "1");
        Sub("1301", "موجودی کالا", "13");
        Sub("1302", "موجودی مواد اولیه", "13");
        General("14", "پیش\u200Cپرداخت\u200Cها و مالیات\u200Cهای دریافتنی", "1");
        Sub("1401", "پیش\u200Cپرداخت\u200Cها", "14", requiresDetail: true);
        Sub("1402", "مالیات بر ارزش افزوده خرید", "14");

        Group("2", "دارایی\u200Cهای غیرجاری", AccountNature.Asset);
        General("21", "دارایی\u200Cهای ثابت مشهود", "2");
        Sub("2101", "اثاثه و منصوبات", "21");
        Sub("2102", "ماشین\u200Cآلات و تجهیزات", "21");
        Sub("2103", "وسایل نقلیه", "21");
        Sub("2104", "استهلاک انباشته", "21", normal: BalanceSide.Credit);

        Group("3", "بدهی\u200Cهای جاری", AccountNature.Liability);
        General("31", "حساب\u200Cها و اسناد پرداختنی", "3");
        Sub("3101", "حساب\u200Cهای پرداختنی تجاری", "31", requiresDetail: true);
        Sub("3102", "اسناد پرداختنی (چک\u200Cهای پرداختی)", "31");
        Sub("3103", "سایر حساب\u200Cهای پرداختنی", "31", requiresDetail: true);
        General("32", "مالیات و ذخایر", "3");
        Sub("3201", "مالیات بر ارزش افزوده فروش", "32");
        Sub("3202", "مالیات و عوارض پرداختنی", "32");
        Sub("3203", "حقوق و دستمزد پرداختنی", "32");
        General("33", "پیش\u200Cدریافت\u200Cها", "3");
        Sub("3301", "پیش\u200Cدریافت از مشتریان", "33", requiresDetail: true);

        Group("4", "بدهی\u200Cهای غیرجاری", AccountNature.Liability);
        General("41", "بدهی\u200Cهای بلندمدت", "4");
        Sub("4101", "تسهیلات مالی بلندمدت", "41");

        Group("5", "حقوق صاحبان سرمایه", AccountNature.Equity);
        General("51", "سرمایه و اندوخته\u200Cها", "5");
        Sub("5101", "سرمایه", "51");
        Sub("5102", "جاری شرکا", "51", requiresDetail: true);
        Sub("5103", "اندوخته قانونی", "51");
        Sub("5104", "سود (زیان) انباشته", "51");

        Group("6", "درآمد\u200Cها", AccountNature.Revenue);
        General("61", "درآمد عملیاتی", "6");
        Sub("6101", "فروش کالا", "61");
        Sub("6102", "فروش خدمات", "61");
        Sub("6103", "برگشت از فروش و تخفیفات", "61", normal: BalanceSide.Debit);
        General("62", "سایر درآمدها", "6");
        Sub("6201", "سود سپرده بانکی", "62");
        Sub("6202", "سایر درآمدها", "62");
        Sub("6203", "مازاد انبار", "62");

        Group("7", "بهای تمام\u200Cشده و هزینه\u200Cها", AccountNature.Expense);
        General("71", "بهای تمام\u200Cشده", "7");
        Sub("7101", "بهای تمام\u200Cشدهٔ کالای فروش\u200Cرفته", "71");
        General("72", "هزینه\u200Cهای عملیاتی", "7");
        Sub("7201", "حقوق و دستمزد", "72");
        Sub("7202", "اجاره", "72");
        Sub("7203", "آب، برق، گاز و تلفن", "72");
        Sub("7204", "حمل و نقل", "72");
        Sub("7205", "تبلیغات و بازاریابی", "72");
        Sub("7206", "ملزومات مصرفی", "72");
        Sub("7207", "استهلاک", "72");
        Sub("7208", "سایر هزینه\u200Cهای عملیاتی", "72");
        Sub("7209", "ضایعات و مصرف کالا", "72");
        Sub("7210", "کسری انبار", "72");
        General("73", "هزینه\u200Cهای مالی", "7");
        Sub("7301", "کارمزد بانکی", "73");
        Sub("7302", "سود تسهیلات مالی", "73");

        return list;
    }
}
