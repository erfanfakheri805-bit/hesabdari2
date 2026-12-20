; Persian messages for the AccountingERP installer.
; Read after Default.isl (see [Languages] in AccountingERP.iss), so a message that is not listed here stays English
; instead of missing. UTF-8 without a BOM, as Inno Setup recommends. Keep %1 %2 %n and [name] [name/ver] [gb] [mb] as they are.

[LangOptions]
LanguageName=<0641><0627><0631><0633><06CC>
LanguageID=$0429
LanguageCodePage=0
RightToLeft=yes
DialogFontName=Tahoma
DialogFontSize=9
WelcomeFontName=Tahoma
WelcomeFontSize=12
TitleFontName=Tahoma
TitleFontSize=29
CopyrightFontName=Tahoma
CopyrightFontSize=8

[Messages]
SetupAppTitle=نصب
SetupWindowTitle=نصب %1
UninstallAppTitle=حذف
UninstallAppFullTitle=حذف %1

InformationTitle=اطلاعات
ConfirmTitle=تأیید
ErrorTitle=خطا

SetupLdrStartupMessage=%1 روی رایانهٔ شما نصب می‌شود. ادامه می‌دهید؟
LdrCannotCreateTemp=ساخت فایل موقت ممکن نیست. نصب متوقف شد.
LdrCannotExecTemp=اجرای فایل موقت ممکن نیست. نصب متوقف شد.
SetupAlreadyRunning=نصب‌کننده هم‌اکنون در حال اجراست.

WindowsVersionNotSupported=این برنامه با نسخهٔ ویندوز این رایانه سازگار نیست. دست‌کم ویندوز ۷ با سرویس‌پک ۱ لازم است.
WinVersionTooLowError=این برنامه به %1 نسخهٔ %2 یا بالاتر نیاز دارد.
WinVersionTooHighError=این برنامه روی %1 نسخهٔ %2 یا بالاتر نصب نمی‌شود.
OnlyOnTheseArchitectures=این برنامه فقط روی ویندوزی نصب می‌شود که برای این معماری پردازنده ساخته شده است:%n%n%1
AdminPrivilegesRequired=برای نصب این برنامه باید با دسترسی مدیر وارد ویندوز شوید.
SetupAppRunningError=نصب‌کننده دید که %1 در حال اجراست.%n%nلطفاً برنامه را ببندید و «تأیید» را بزنید، یا برای خروج «انصراف» را بزنید.
UninstallAppRunningError=حذف‌کننده دید که %1 در حال اجراست.%n%nلطفاً برنامه را ببندید و «تأیید» را بزنید، یا برای خروج «انصراف» را بزنید.

ErrorCreatingDir=نصب‌کننده نتوانست پوشهٔ «%1» را بسازد.
ErrorTooManyFilesInDir=ساخت فایل در پوشهٔ «%1» ممکن نیست، چون فایل‌های آن بیش از حد زیاد است.

ExitSetupTitle=خروج از نصب
ExitSetupMessage=نصب کامل نشده است. اگر اکنون خارج شوید برنامه نصب نمی‌شود.%n%nمی‌توانید بعداً دوباره نصب‌کننده را اجرا کنید.%n%nخارج می‌شوید؟

ButtonBack=قبلی
ButtonNext=بعدی
ButtonInstall=نصب
ButtonOK=تأیید
ButtonCancel=انصراف
ButtonYes=بله
ButtonYesToAll=بله برای همه
ButtonNo=خیر
ButtonNoToAll=خیر برای همه
ButtonFinish=پایان
ButtonBrowse=انتخاب...
ButtonWizardBrowse=انتخاب...
ButtonNewFolder=ساخت پوشهٔ جدید

ClickNext=برای ادامه «بعدی» و برای خروج از نصب «انصراف» را بزنید.
BrowseDialogTitle=انتخاب پوشه
BrowseDialogLabel=یک پوشه را از فهرست انتخاب کنید و «تأیید» را بزنید.
NewFolderName=پوشهٔ جدید

WelcomeLabel1=به نصب‌کنندهٔ [name] خوش آمدید
WelcomeLabel2=[name/ver] روی رایانهٔ شما نصب می‌شود.%n%nپیش از ادامه، برنامه‌های دیگر را ببندید.

WizardSelectDir=انتخاب محل نصب
SelectDirDesc=[name] در کدام پوشه نصب شود؟
SelectDirLabel3=[name] در پوشهٔ زیر نصب می‌شود.
SelectDirBrowseLabel=برای ادامه «بعدی» را بزنید. اگر پوشهٔ دیگری می‌خواهید «انتخاب» را بزنید.
DiskSpaceGBLabel=دست‌کم [gb] گیگابایت فضای خالی لازم است.
DiskSpaceMBLabel=دست‌کم [mb] مگابایت فضای خالی لازم است.
CannotInstallToNetworkDrive=نصب روی درایو شبکه ممکن نیست.

WizardSelectTasks=کارهای اضافی
SelectTasksDesc=کدام کارهای اضافی انجام شود؟
SelectTasksLabel2=کارهای اضافهٔ دلخواه را انتخاب کنید و «بعدی» را بزنید.

WizardReady=آمادهٔ نصب
ReadyLabel1=همه‌چیز برای نصب [name] روی رایانهٔ شما آماده است.
ReadyLabel2a=برای شروع نصب «نصب» را بزنید. اگر می‌خواهید تنظیمی را ببینید یا عوض کنید «قبلی» را بزنید.
ReadyLabel2b=برای شروع نصب «نصب» را بزنید.
ReadyMemoDir=محل نصب:
ReadyMemoTasks=کارهای اضافی:

WizardPreparing=آماده‌سازی نصب
PreparingDesc=نصب‌کننده در حال آماده‌سازی نصب [name] است.
WizardInstalling=در حال نصب
InstallingLabel=لطفاً صبر کنید تا [name] روی رایانهٔ شما نصب شود.
StatusClosingApplications=بستن برنامه‌های در حال اجرا...
StatusCreateDirs=در حال ساخت پوشه‌ها...
StatusExtractFiles=در حال بیرون‌آوردن فایل‌ها...
StatusCreateIcons=در حال ساخت میان‌برها...
StatusRegisterFiles=در حال ثبت فایل‌ها...
StatusSavingUninstall=در حال ذخیرهٔ اطلاعات حذف...
StatusRunProgram=در حال پایان نصب...
StatusRestartingApplications=در حال راه‌اندازی دوبارهٔ برنامه‌ها...
StatusRollback=در حال برگرداندن تغییرات...

FinishedHeadingLabel=نصب [name] تمام شد
FinishedLabelNoIcons=[name] روی رایانهٔ شما نصب شد.
FinishedLabel=[name] روی رایانهٔ شما نصب شد. برای اجرا از میان‌بر آن استفاده کنید.
ClickFinish=برای بستن نصب‌کننده «پایان» را بزنید.

ConfirmUninstall=آیا مطمئنید که %1 و همهٔ بخش‌های آن حذف شوند؟
UninstallStatusLabel=لطفاً صبر کنید تا %1 از رایانهٔ شما حذف شود.
UninstalledAll=%1 با موفقیت از رایانهٔ شما حذف شد.
UninstalledMost=حذف %1 تمام شد.%n%nبرخی بخش‌ها حذف نشدند و باید خودتان پاکشان کنید.
StatusUninstalling=در حال حذف %1...

[CustomMessages]
NameAndVersion=%1 نسخهٔ %2
AdditionalIcons=میان‌برهای بیشتر:
CreateDesktopIcon=ایجاد میان‌بر روی دسکتاپ
UninstallProgram=حذف %1
LaunchProgram=اجرای %1
ShortcutName=حسابداری
OldWindowsNote=ویندوز این رایانه قدیمی‌تر از ویندوز ۱۰ است. مایکروسافت برنامه‌های ساخته‌شده با .NET 10 را روی آن رسماً پشتیبانی نمی‌کند. نصب انجام می‌شود و برنامه معمولاً اجرا می‌شود، ولی تضمین نیست؛ اگر برنامه باز نشد یا خطا داد، ویندوز را به‌روز کنید (ویندوز ۷ باید سرویس‌پک ۱ داشته باشد) یا از ویندوز ۱۰ استفاده کنید.
LowMemoryWarning=حافظهٔ این رایانه کم است (%1 مگابایت). برنامه نصب می‌شود و خودش را سبک تنظیم می‌کند، ولی هنگام کار با آن برنامه‌های دیگر را ببندید تا سریع‌تر باشد.
HardwareLine=رایانهٔ شما: %1 گیگابایت حافظه و %2 هستهٔ پردازنده. برنامه هر بار که باز می‌شود خودش را با همین مشخصات تنظیم می‌کند.
KeptDataNote=اطلاعات حسابداری شما حذف نشد. این اطلاعات در پوشهٔ AccountingERP داخل AppData\Local (در پروفایل ویندوز شما) مانده است. اگر دیگر به آن‌ها نیاز ندارید، خودتان پوشه را پاک کنید.
