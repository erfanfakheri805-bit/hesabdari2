using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AccountingERP.Application.Accounts;
using AccountingERP.Application.Companies;
using AccountingERP.Domain.Accounts;
using AccountingERP.Domain.Journals;
using AccountingERP.Presentation.Wpf.Mvvm;
using AccountingERP.Presentation.Wpf.ViewModels;
using AccountingERP.Shared.Persian;
using Microsoft.Extensions.DependencyInjection;

namespace AccountingERP.Presentation.Wpf;

/// <summary>
/// The big menu. Its groups and their entries follow the structure of the Iranian accounting program NAVID 3 that this
/// application replaces (documents, viewing accounts, account tables, reports, miscellaneous), so its users find everything where they expect it.
/// An entry is either a tab, an action (usually a dialog) or "soon": listed, with an explanation of what it will do.
/// </summary>
public sealed partial class MainViewModel
{
    private static readonly string[] EveryAccount = Array.Empty<string>();

    private static readonly LedgerScope CashScope = new("صندوق", "گردش و مانده صندوق‌ها.", "حساب صندوق", "صندوق‌دار یا صندوق", new[] { "1101" }, "cash");
    private static readonly LedgerScope BankScope = new("بانک‌ها", "گردش و مانده حساب‌های بانکی.", "حساب بانک", "حساب بانکی (تفصیلی)", new[] { "1102" }, "cash");
    private static readonly LedgerScope PettyScope = new("تنخواه‌گردان", "گردش و مانده تنخواه‌های در دست افراد.", "حساب تنخواه", "دارندهٔ تنخواه", new[] { "1103" }, "cash");
    private static readonly LedgerScope NotesReceivableScope = new("اسناد وصولی (چک‌های دریافتی)", "چک‌ها و اسنادی که باید از مشتری‌ها وصول شود.", "حساب اسناد دریافتنی", "شخص", new[] { "1202" }, "cash");
    private static readonly LedgerScope NotesPayableScope = new("اسناد پرداختنی", "چک‌ها و اسنادی که باید به تأمین‌کننده‌ها پرداخت شود.", "حساب اسناد پرداختنی", "شخص", new[] { "3102" }, "cash");
    private static readonly LedgerScope PersonsScope = new("حساب اشخاص", "مانده و گردش حساب مشتری‌ها و تأمین‌کننده‌ها: نخست حساب (مثلاً «دریافتنی»)، بعد شخص را انتخاب کنید.", "حساب (دریافتنی، پرداختنی، پیش‌پرداخت...)", "شخص", new[] { "1201", "1203", "1401", "3101", "3103", "3301" }, "persons");
    private static readonly LedgerScope ExpensesScope = new("هزینه‌ها", "گردش هر حساب هزینه در سال مالی.", "حساب هزینه", "حساب تفصیلی", new[] { "71", "72", "73" }, "ledger");
    private static readonly LedgerScope IncomesScope = new("درآمدها", "گردش هر حساب درآمد در سال مالی.", "حساب درآمد", "حساب تفصیلی", new[] { "61", "62" }, "ledger");
    private static readonly LedgerScope AssetsScope = new("اموال و ماشین‌آلات", "گردش حساب‌های دارایی‌های ثابت.", "حساب دارایی", "حساب تفصیلی", new[] { "2" }, "ledger");

    private IReadOnlyList<NavGroup> BuildCatalog(CurrentContext context)
    {
        NavItem Tab(string key, string title, string icon, Func<ViewModelBase> create, string? tabTitle = null) => new(key, title, icon, create, null, string.Empty, tabTitle);
        NavItem Act(string key, string title, string icon, Func<Task> run) => new(key, title, icon, null, run, string.Empty);
        NavItem Soon(string key, string title, string icon, string description, string meanwhile = "") =>
            new(key, title, icon, null, null, meanwhile.Length == 0 ? description : description + "\n\nتا آن موقع: " + meanwhile);
        NavItem Voucher(VoucherPreset preset, string icon) => Act(preset.Key, preset.Title, icon, () => ShowVoucherAsync(preset));
        NavItem Ledger(string key, LedgerScope scope, string icon) =>
            Tab(key, scope.Title, icon, () => new LedgerViewModel(_runner, _dialogs, context, _performance.Profile, scope));
        NavItem Chart(string title) => Tab("chart", title, "IconTree", () => new AccountsViewModel(_runner, _dialogs, context), "کدینگ حساب‌ها");

        var documents = new NavGroup("documents", "اسناد", "IconDocument", new[]
        {
            new NavSection("خرید و فروش کالا", new[]
            {
                Soon("sale.invoice", "فاکتور فروش", "IconReceipt", "ثبت فاکتور فروش با اقلام کالا، تخفیف و عوارض، نحوهٔ دریافت (نقد، کارت، چک) و صدور خودکار سند حسابداری و کاهش موجودی انبار.", "فروش را با «دریافت نقدی» یا «فروش خدمات» و بقیه را با «سند حسابداری» ثبت کنید."),
                Soon("sale.quick", "فروش بدون فاکتور", "IconReceipt", "فروش سریع و بدون شمارهٔ فاکتور، مثل فروش خرد پشت صندوق، با ثبت خودکار سند."),
                Soon("sale.return", "برگشت از فروش", "IconReceipt", "ثبت برگشت کالا از مشتری، بازگشت آن به انبار و اصلاح حساب مشتری."),
                Soon("purchase.invoice", "فاکتور خرید", "IconCart", "ثبت فاکتور خرید با اقلام کالا، افزایش موجودی انبار و محاسبهٔ قیمت تمام‌شده.", "پرداخت به تأمین‌کننده را با «پرداخت نقدی» ثبت کنید."),
                Soon("purchase.quick", "خرید بدون فاکتور", "IconCart", "ثبت سریع خرید کالا بدون شمارهٔ فاکتور."),
                Soon("purchase.return", "برگشت از خرید", "IconCart", "ثبت برگشت کالا به تأمین‌کننده و اصلاح انبار و حساب او."),
                Soon("stock.waste", "ضایعات یا مصرف کالا", "IconBox", "کم‌کردن کالای خراب‌شده یا مصرف‌شده از موجودی و ثبت هزینهٔ آن."),
                Soon("stock.assembly", "مونتاژ / ترکیب کالا", "IconBox", "ساخت یک کالای جدید از ترکیب چند کالا، مثل بستهٔ هدیه."),
                Soon("stock.count", "انبارگردانی", "IconBox", "مقایسهٔ موجودی شمارش‌شده با موجودی دفتری و ثبت سند اختلاف."),
                Soon("stock.convert", "تبدیل کالا یا انتقال بین کاردکس‌ها", "IconBox", "تبدیل یک کالا به کالای دیگر یا انتقال موجودی بین کارت‌های کالا."),
                Soon("stock.inout", "ورود و خروج کالا", "IconBox", "ثبت ورود یا خروج کالا بدون فاکتور، مثل امانی و نمونه."),
                Soon("stock.transfer", "انتقال بین انبارها", "IconBox", "جابه‌جایی کالا از یک انبار به انبار دیگر.")
            }),
            new NavSection("نقد و بانک", new[]
            {
                Voucher(VoucherPresets.CashReceipt, "IconCash"),
                Soon("cheque.receive", "دریافت چک", "IconCash", "ثبت چک دریافتی از مشتری با شمارهٔ چک، بانک، سررسید و وضعیت (در جریان وصول، وصول‌شده، برگشتی).", "دریافت را روی حساب «اسناد دریافتنی (۱۲۰۲)» با «سند حسابداری» ثبت کنید."),
                Voucher(VoucherPresets.CashPayment, "IconWallet"),
                Soon("cheque.pay", "پرداخت چک", "IconWallet", "ثبت چک پرداختی به تأمین‌کننده با سررسید و پیگیری وضعیت آن.", "پرداخت را روی حساب «اسناد پرداختنی (۳۱۰۲)» با «سند حسابداری» ثبت کنید."),
                Voucher(VoucherPresets.BankDeposit, "IconBank"),
                Soon("cash.compound", "دریافت و پرداخت مرکب", "IconCash", "یک سند که هم‌زمان چند دریافت و پرداخت دارد (نقد، چک و حواله)."),
                Voucher(VoucherPresets.InternalTransfer, "IconBank"),
                Soon("cheque.guarantee", "چک‌های انتظامی", "IconCash", "نگهداری چک‌های تضمینی که قرار نیست وصول شوند."),
                Soon("bank.operations", "عملیات بانکی", "IconBank", "عملیات بانکی مثل واریز، برداشت، حواله و مغایرت‌گیری با صورت‌حساب بانک.")
            }),
            new NavSection("هزینه‌ها", new[]
            {
                Voucher(VoucherPresets.ExpensePayment, "IconWallet"),
                Voucher(VoucherPresets.ExpenseReturn, "IconWallet"),
                Soon("expense.compound", "پرداخت هزینه‌ها - مرکب", "IconWallet", "ثبت چند هزینه در یک سند.", "هر هزینه را جداگانه با «پرداخت هزینه» ثبت کنید."),
                Soon("expense.goods", "پرداخت هزینهٔ خرید کالا", "IconWallet", "ثبت هزینه‌های جانبی خرید (حمل، گمرک و...) و تسهیم آن روی بهای کالا."),
                Voucher(VoucherPresets.BankFeePayment, "IconBank"),
                Voucher(VoucherPresets.BankFeeReturn, "IconBank")
            }),
            new NavSection("درآمدها", new[]
            {
                Voucher(VoucherPresets.ServiceSale, "IconTrend"),
                Voucher(VoucherPresets.OtherIncome, "IconTrend"),
                Soon("income.group", "سایر درآمدها - گروهی", "IconTrend", "ثبت چند درآمد در یک سند.", "هر درآمد را جداگانه با «سایر درآمدها» ثبت کنید."),
                Voucher(VoucherPresets.ServiceSaleReturn, "IconTrend"),
                Voucher(VoucherPresets.OtherIncomeReturn, "IconTrend")
            }),
            new NavSection("خرید و فروش متفرقه", new[]
            {
                Soon("asset.buy", "خرید اموال و تجهیزات", "IconStorage", "ثبت خرید دارایی ثابت (ماشین‌آلات، لوازم اداری) و محاسبهٔ استهلاک آن."),
                Soon("asset.sell", "فروش اموال و تجهیزات", "IconStorage", "ثبت فروش دارایی ثابت و سود یا زیان آن."),
                Soon("misc.buy", "خرید کالای متفرقه", "IconCart", "ثبت خرید کالای غیرتجاری بدون ورود به انبار."),
                Soon("misc.sell", "فروش کالای متفرقه", "IconCart", "ثبت فروش کالای غیرتجاری بدون خروج از انبار.")
            }),
            new NavSection("سایر اسناد", new[]
            {
                Act("entry.opening", "سند افتتاحیه", "IconDocument", () => ShowEntryAsync(JournalEntryType.Opening, "سند افتتاحیه")),
                Act("entry.new", "سند حسابداری", "IconDocument", () => ShowEntryAsync(JournalEntryType.General, "سند حسابداری جدید")),
                Soon("person.transfer", "دریافت و پرداخت بین اشخاص", "IconPeople", "انتقال بدهی یا طلب از یک شخص به شخص دیگر.", "با «سند حسابداری»: بدهکار شخص اول، بستانکار شخص دوم."),
                Soon("discount.sale", "تخفیف از فروش", "IconReceipt", "ثبت تخفیف به مشتری پس از صدور فاکتور.", "با «سند حسابداری»: بدهکار حساب ۶۱۰۳، بستانکار حساب دریافتنی مشتری."),
                Soon("discount.purchase", "تخفیف از خرید", "IconCart", "ثبت تخفیف دریافتی از تأمین‌کننده."),
                Soon("fx.revalue", "تسعیر نرخ ارز", "IconTrend", "اصلاح مانده حساب‌های ارزی با نرخ جدید."),
                Soon("payroll", "سند حقوق", "IconPeople", "ثبت حقوق و دستمزد، بیمه و مالیات کارکنان."),
                Soon("pos.import", "دریافت اسناد از پایانهٔ فروش", "IconCash", "وارد کردن فروش‌های ثبت‌شده در دستگاه کارتخوان یا صندوق فروش."),
                Act("entry.closing", "سند اختتامیه", "IconDocument", () => ShowEntryAsync(JournalEntryType.Closing, "سند اختتامیه")),
                Tab("journals", "لیست اسناد", "IconDocument", () => new JournalListViewModel(_runner, _dialogs, context, _performance.Profile))
            })
        });

        var viewing = new NavGroup("viewing", "مشاهده حساب‌ها", "IconBook", new[]
        {
            new NavSection("کالا، نقد و بانک", new[]
            {
                Soon("view.kardex", "کاردکس کالا", "IconBox", "کارت هر کالا با ورود، خروج و مانده پس از هر تراکنش."),
                Ledger("view.cash", CashScope, "IconCash"),
                Ledger("view.bank", BankScope, "IconBank"),
                Ledger("view.petty", PettyScope, "IconWallet"),
                Soon("view.fxcash", "وجوه نقد و بانک ارزی", "IconBank", "مانده و گردش حساب‌های ارزی."),
                Ledger("view.notes.in", NotesReceivableScope, "IconDocument"),
                Soon("view.notes.bank", "اسناد وصولی نزد بانک", "IconDocument", "چک‌هایی که برای وصول به بانک سپرده شده‌اند."),
                Ledger("view.notes.out", NotesPayableScope, "IconDocument")
            }),
            new NavSection("اشخاص و حساب‌ها", new[]
            {
                Ledger("view.persons", PersonsScope, "IconPeople"),
                Soon("view.persons.fx", "حساب اشخاص ارزی", "IconPeople", "مانده و گردش حساب اشخاصی که با ارز کار می‌کنید."),
                Ledger("view.expenses", ExpensesScope, "IconWallet"),
                Ledger("view.incomes", IncomesScope, "IconTrend"),
                Ledger("view.assets", AssetsScope, "IconStorage"),
                Ledger("view.all", LedgerScope.All, "IconBook")
            })
        });

        var tables = new NavGroup("tables", "جدول حساب‌ها", "IconTree", new[]
        {
            new NavSection("تعریف و ویرایش", new[]
            {
                Soon("def.goods", "کالاها", "IconBox", "تعریف کالا و خدمات: کد، نام، واحد، قیمت خرید و فروش، نرخ مالیات و موجودی اول دوره."),
                Soon("def.banks", "بانک‌ها", "IconBank", "تعریف حساب‌های بانکی: نام بانک، شعبه، شمارهٔ حساب و کارت.", "هر حساب بانکی را در «اشخاص» (حساب تفصیلی) تعریف کنید و در سند حساب ۱۱۰۲ را با آن انتخاب کنید."),
                Soon("def.petty", "تنخواه‌گردان", "IconWallet", "تعریف تنخواه‌های در دست افراد و سقف هر کدام."),
                Tab("details", "اشخاص", "IconPeople", () => new DetailsViewModel(_runner, _dialogs, context)),
                Chart("هزینه‌ها"),
                Chart("درآمدها"),
                Soon("def.assets", "اموال و ماشین‌آلات", "IconStorage", "تعریف دارایی‌های ثابت، تاریخ خرید و نرخ استهلاک."),
                Chart("سایر حساب‌ها"),
                Chart("کدینگ دفاتر کل و معین"),
                Soon("def.warehouses", "لیست انبارها", "IconBox", "تعریف انبارها و انبارداران."),
                Soon("def.chequebook", "معرفی دستهٔ چک جدید", "IconDocument", "ثبت دسته‌چک بانکی با شمارهٔ شروع و پایان برای پیگیری چک‌های خرج‌شده و باطل‌شده.")
            })
        });

        var reports = new NavGroup("reports", "گزارش‌ها", "IconChart", new[]
        {
            new NavSection("حسابداری", new[]
            {
                Ledger("view.all", LedgerScope.All, "IconBook"),
                Tab("trial", "تراز آزمایشی", "IconChart", () => new TrialBalanceViewModel(_runner, _dialogs, context)),
                Tab("statements", "صورت‌حساب سود و زیان", "IconTrend", () => new StatementsViewModel(_runner, context), "صورت‌های مالی"),
                Tab("statements", "ترازنامه", "IconChart", () => new StatementsViewModel(_runner, context), "صورت‌های مالی"),
                Soon("report.cashflow", "گزارش گردش مالی", "IconTrend", "خلاصهٔ ورود و خروج پول در بازهٔ دلخواه."),
                Ledger("view.persons", PersonsScope, "IconPeople")
            }),
            new NavSection("کالا و چک", new[]
            {
                Soon("report.stock", "گردش و موجودی کالا", "IconBox", "گزارش ورود، خروج و موجودی هر کالا و انبار."),
                Soon("report.cheques", "لیست چک‌ها", "IconDocument", "فهرست چک‌های دریافتی و پرداختی با سررسید و وضعیت."),
                Soon("report.chequebook", "گزارش دستهٔ چک", "IconDocument", "وضعیت برگه‌های هر دستهٔ چک.")
            }),
            new NavSection("چاپ", new[]
            {
                Soon("print.chart", "چاپ جدول حساب‌ها", "IconPrint", "چاپ فهرست حساب‌ها."),
                Soon("print.documents", "چاپ اسناد", "IconPrint", "چاپ سند حسابداری با امضا و مهر."),
                Soon("report.custom", "گزارش‌های سفارشی", "IconChart", "ساخت گزارش دلخواه با ستون‌ها و فیلترهای شما.")
            })
        });

        var misc = new NavGroup("misc", "متفرقه", "IconSettings", new[]
        {
            new NavSection("نگهداری اطلاعات", new[]
            {
                Tab("backup", "پشتیبان‌گیری", "IconStorage", () => new BackupViewModel(_runner, _dialogs), "پشتیبان‌گیری و بازیابی"),
                Tab("backup", "بازیابی", "IconStorage", () => new BackupViewModel(_runner, _dialogs), "پشتیبان‌گیری و بازیابی"),
                Soon("misc.rebuild", "بازسازی", "IconSettings", "بررسی و ترمیم پایگاه داده پس از قطع ناگهانی برق."),
                Soon("misc.books", "ایجاد و حذف دفاتر", "IconBook", "ساخت دفتر (شرکت) جدید و ورود به دفاتر دیگر.")
            }),
            new NavSection("ابزارها", new[]
            {
                Act("settings", "تنظیمات", "IconSettings", () => { OpenSettings(); return Task.CompletedTask; }),
                Soon("misc.ras", "راس‌گیری", "IconCalendar", "محاسبهٔ میانگین موزون سررسید چک‌ها و بدهی‌های یک شخص."),
                Soon("misc.cheque.print", "چاپ چک", "IconPrint", "چاپ چک روی برگهٔ چک بانک‌ها."),
                Soon("misc.pos", "اتصال به پایانهٔ فروش", "IconCash", "اتصال به دستگاه کارتخوان و سامانهٔ صندوق فروش.")
            })
        });

        return new[] { documents, viewing, tables, reports, misc };
    }

    private static List<AccountOption> Options(IEnumerable<Account> accounts, string[] prefixes) =>
        accounts
            .Where(account => account.IsActive && account.IsPostable
                && (prefixes.Length == 0 || prefixes.Any(prefix => account.Code.StartsWith(prefix, StringComparison.Ordinal))))
            .OrderBy(account => account.Code, StringComparer.Ordinal)
            .Select(account => new AccountOption(account.Id, PersianText.ToPersianDigits(account.Code) + " - " + account.Title))
            .ToList();

    private static List<DetailOption> DetailChoices(IEnumerable<DetailAccount> details) =>
        details
            .Where(detail => detail.IsActive)
            .OrderBy(detail => detail.Code, StringComparer.Ordinal)
            .Select(detail => new DetailOption(detail.Id, PersianText.ToPersianDigits(detail.Code) + " - " + detail.Title))
            .ToList();

    private async Task<(IReadOnlyList<Account> Accounts, IReadOnlyList<DetailAccount> Details)> LoadLookupsAsync()
    {
        var context = _context ?? throw new InvalidOperationException("No company is open.");
        var accounts = await _runner.RunAsync(provider => provider.GetRequiredService<ChartOfAccountsService>().ListAccountsAsync(context.CompanyId));
        var details = await _runner.RunAsync(provider => provider.GetRequiredService<ChartOfAccountsService>().ListDetailAccountsAsync(context.CompanyId));
        return (accounts, details);
    }

    private async Task ShowVoucherAsync(VoucherPreset preset)
    {
        var context = _context ?? throw new InvalidOperationException("No company is open.");
        var (accounts, details) = await LoadLookupsAsync();
        var dialog = new VoucherViewModel(preset, _runner, context, Options(accounts, preset.FundPrefixes), Options(accounts, preset.CounterPrefixes), DetailChoices(details));
        if (_dialogs.ShowDialog(dialog) == true)
        {
            StatusText = "سند ثبت شد.";
            RefreshTabs();
        }
    }

    private async Task ShowEntryAsync(JournalEntryType type, string title)
    {
        var context = _context ?? throw new InvalidOperationException("No company is open.");
        var (accounts, details) = await LoadLookupsAsync();
        var dialog = new JournalEntryViewModel(_runner, context, Options(accounts, EveryAccount), DetailChoices(details), type, title);
        if (_dialogs.ShowDialog(dialog) == true)
        {
            StatusText = "سند ثبت شد.";
            RefreshTabs();
        }
    }
}
