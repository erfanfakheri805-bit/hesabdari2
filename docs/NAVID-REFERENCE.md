# NAVID 3 reference and coverage

Source: 20 photos that the user took of **NAVID 3** ("حسابداری هوشمند نوید", by "پایدار ارقام"; title bar `NVD3 [MHS] A1`) running on a
Windows 7 computer. This program is meant to replace it: same mental model and menu structure, far better look, easier to use, with a built-in tutorial.
Nothing here is copied from Navid (no assets, no code); it is a description of behaviour to reproduce.

Conventions seen in Navid: Persian digits, dates as `yy/mm/dd` (`05/09/13` = 1405/09/13), document numbers as `12776/00` (number/sub-number),
amounts with `.` as thousands separator in rials, a "miscellaneous person" (متفرقه) for walk-in cash customers, every operation produces an accounting document,
keyboard-first work (letters A-F open the top menus, numbers pick entries, F-keys inside windows).

## Menu map and coverage

Status: **done** = works in this program today, **view** = done through a ledger view, **planned** = listed in the menu as "به‌زودی" with a description (see `MainViewModel.Catalog.cs`).

### A. اسناد (Documents)

| Navid entry | Status | Here |
|---|---|---|
| فاکتور فروش / فروش بدون فاکتور / برگشت از فروش | planned | `sale.invoice`, `sale.quick`, `sale.return` |
| فاکتور خرید / خرید بدون فاکتور / برگشت از خرید | planned | `purchase.invoice`, `purchase.quick`, `purchase.return` |
| ضایعات یا مصرف کالا، مونتاژ/ترکیب، انبارگردانی، تبدیل/انتقال بین کاردکس‌ها، ورود و خروج کالا، انتقال بین انبارها | planned | `stock.*` |
| دریافت نقدی, پرداخت نقدی | done | `VoucherPresets.CashReceipt/CashPayment` |
| دریافت چک, پرداخت چک, چک‌های انتظامی | planned | `cheque.*` |
| واریز نقدی به بانک, مبادلات داخلی | done | `BankDeposit`, `InternalTransfer` |
| دریافت پرداخت مرکب, عملیات بانکی | planned | `cash.compound`, `bank.operations` |
| پرداخت هزینه, برگشت از هزینه, کارمزد بانکی (پرداخت و برگشت) | done | `ExpensePayment`, `ExpenseReturn`, `BankFeePayment`, `BankFeeReturn` |
| پرداخت هزینه‌ها - مرکب, پرداخت هزینه خرید کالا | planned | `expense.compound`, `expense.goods` |
| فروش خدمات, سایر درآمدها, برگشت از فروش خدمات, برگشت از سایر درآمدها | done | `ServiceSale`, `OtherIncome`, `ServiceSaleReturn`, `OtherIncomeReturn` |
| سایر درآمدها - گروهی | planned | `income.group` |
| خرید/فروش اموال و تجهیزات، خرید/فروش کالای متفرقه | planned | `asset.*`, `misc.*` |
| سند افتتاحیه, سند حسابداری, سند اختتامیه | done | `ShowEntryAsync(JournalEntryType...)` |
| دریافت پرداخت بین اشخاص, تخفیف از فروش, تخفیف از خرید, تسعیر نرخ ارز, سند حقوق, دریافت اسناد از پایانه فروش | planned | `person.transfer`, `discount.*`, `fx.revalue`, `payroll`, `pos.import` |
| لیست اسناد | done | `JournalListViewModel` |

### B. مشاهده حساب‌ها (View accounts)

| Navid entry | Status | Here |
|---|---|---|
| کاردکس کالا | planned | `view.kardex` |
| صندوق, بانک‌ها, تنخواه‌گردان | view | `LedgerScope` on 1101 / 1102 / 1103 |
| وجوه نقد و بانک ارزی, حساب اشخاص ارزی | planned | `view.fxcash`, `view.persons.fx` |
| اسناد وصولی نزد صندوق, اسناد پرداختنی | view | `LedgerScope` on 1202 / 3102 |
| اسناد وصولی نزد بانک | planned | `view.notes.bank` |
| حساب اشخاص | view | `LedgerScope` on 1201, 1203, 1401, 3101, 3103, 3301 (a one-screen statement across all accounts of a person is **planned**) |
| هزینه‌ها, درآمدها, اموال و ماشین‌آلات, سایر حساب‌ها | view | `LedgerScope` on 71-73, 61-62, 2, all |

### C. جدول حساب‌ها (Account tables)

| Navid entry | Status | Here |
|---|---|---|
| کالاها, لیست انبارها | planned | `def.goods`, `def.warehouses` |
| بانک‌ها, تنخواه‌گردان | planned | `def.banks`, `def.petty` (today: detail accounts) |
| اشخاص | partial | detail accounts screen (typed persons with contact data are **planned**) |
| هزینه‌ها, درآمدها, سایر حساب‌ها, کدینگ دفاتر کل و معین | done | chart-of-accounts screen |
| اموال و ماشین‌آلات, معرفی دسته چک جدید | planned | `def.assets`, `def.chequebook` |

### D. گزارش‌ها (Reports)

| Navid entry | Status | Here |
|---|---|---|
| دفاتر حسابداری, تراز آزمایشی, صورتحساب سود و زیان, ترازنامه | done | ledger, trial balance, statements |
| گزارش حساب اشخاص | view | persons ledger view |
| گردش و موجودی کالا, گزارش گردش مالی, لیست چک‌ها, گزارش دسته چک | planned | `report.*` |
| چاپ جدول حساب‌ها, چاپ اسناد, گزارش‌های سفارشی | planned | `print.*`, `report.custom` |

### E. متفرقه (Miscellaneous) and F. خروج (Exit)

| Navid entry | Status | Here |
|---|---|---|
| پشتیبانی (Backup), بازیابی (Restore), تنظیمات | done | backup screen, settings dialog |
| بازسازی, راس‌گیری, چاپ چک, اتصال به پایانه ارقام, ایجاد و حذف دفاتر | planned | `misc.*` |
| خروج | done | the close button of the top bar |
| ورود به دفاتر دیگر | planned | `misc.books` |

## Windows worth reproducing

**Sales invoice (فاکتور فروش)**: invoice number (`9665/00`), document number (`12776/00`), document date, description 1. Buttons: F2 document details, **F3 buyer**
(window "مشخصات خریدار": code or name, with the buyer's **previous debt** and the **number of cheques not yet due** shown; F8 persons, F7 other accounts,
F6 foreign-currency accounts, F5 miscellaneous person, F2 edit, F11 view account, F10 cheque list, F9 accept), **F4 goods items** (count, amount in rials),
**F5 discounts and levies** (total discount+levies, grand total with them), **F6 how it is received** (total received, total paid), F8 read temporary file,
F10 save to temporary file (a draft), F9 register the document, F7 print, Esc cancel.

**Goods items window ("فروش کالا و خدمات")**: grid with code, goods name, count, unit, unit price, discount, total, second count; below it goods name, specification,
technical number, warehouse name; F3 list, F5 sell services, F7 technical number, F11/F12 search in the list, F9 accept, Ctrl+Del delete; footer with grand total and row count.

**Documents list**: columns last edit (date and time), date, document number, description (for example "فاکتور ۹۶۵۲ فروش به متفرقه"), amount. Buttons: Esc exit, F7 print,
Ctrl+E Excel, F12 continue search, F11 search, F6 daily document, F5 standard document, F2 edit, F4 add.

**Select persons account**: general account title, subsidiary account title, detail account code (F4) and title (F5); hint: type part of the name or press F3 for the list, then F9.

## What to copy and what to do better

Copy: the menu vocabulary and order, the F-key habits, "previous debt" and "unmatured cheques" on the invoice, the miscellaneous person, temporary files (drafts), the document list columns.
Do better: modern flat look, a big menu instead of nested menus, tabs, a dashboard, clear Persian messages, an in-app tutorial, searchable lists, undo-free but reversible documents (reversal instead of editing).
