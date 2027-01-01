# RoutePilot 1.0.77

### العربية
- إصلاح DHCP للهوتسبوت بيتحقق من حالة مشاركة ويندوز وبيحاول يرجّع الخدمة لو إعادة التشغيل فشلت. تشغيل الخدمة لوحده ما يضمنش إن الجهاز استلم عنوان.
- من إعدادات الويب على الكمبيوتر، تقدر تسمح للمسؤول بإصلاح DHCP مرة واحدة بعد إيقاف المشاركة. لازم تأكيد كلمة المرور. ممكن تنقطع الشبكات الافتراضية مؤقتًا.
- مؤشر DHCP بيتجاهل الردود التالفة أو الناقصة بدل ما يعرض تأكيد استلام عنوان بالخطأ.
- طلبات DNS المعلّقة للمواقع المرصودة بتتلغي عند تغيير القواعد أو إعادة ضبط الساعة أو الخروج.

### English
- Hotspot DHCP repair checks Windows sharing and attempts recovery after a failed restart. Service status does not confirm a client lease.
- Desktop web settings can authorize one administrator DHCP repair with password confirmation while sharing is off. Virtual networks may disconnect briefly.
- The DHCP indicator ignores malformed or incomplete options instead of reporting a false ACK.
- Pending DNS lookups for observed sites stop on rule refresh, clock reconciliation or exit.

## 1.0.76

### العربية
- لوحة الويب بتلغي طلب التقرير القديم لما تغيّر نطاقه أو تطلب تقرير تاني.
- تغيير فلاتر النتائج بيلغي تصدير Excel الجاري. التنقل بين الصفحات بيحتفظ بالتصدير لنفس النتائج.
- خادم RoutePilot بيوقف تجهيز ملف Excel لما طلب التحميل يتلغي.

### English
- The dashboard cancels an obsolete report when its scope changes or another report begins.
- Changing result filters cancels the current Excel export. Paging through the same results keeps the export running.
- RoutePilot stops building the Excel workbook when its request is cancelled.

## 1.0.75

### العربية
- إيقاف التقاط الشبكة بينتظر تنظيف خدمة DNS ومساعد تصنيف المواقع لفترة محددة. طلبات إغلاق DNS المتزامنة بتنتظر نفس عملية التنظيف.
- لوحة الويب بتدي الطلبات الجارية وقت محدود تنتهي، وبتلغي الجلسات أثناء الإغلاق.
- إغلاق نافذة مراقبة الشبكة بيلغي الفحوصات الجارية ويحرر موارد النافذة. الخروج من RoutePilot بيحرر قائمة أيقونة النظام.

### English
- Capture shutdown waits for local DNS and classifier cleanup within a time limit. Concurrent DNS shutdown requests share one cleanup task.
- The web dashboard gives in-flight requests a short drain window and revokes sessions at shutdown.
- Closing the network monitor cancels its probes and releases window resources. RoutePilot exit disposes the notification-area menu.

## 1.0.74

### العربية
- تصدير Excel من البرنامج والويب بيتعامل مع محارف التحكم داخل الأسماء والنصوص، مع الحفاظ على العربي والرموز.
- فتح تفاصيل جهاز من الويب بينقل تركيز الكيبورد لزر الرجوع. الرجوع بيرجّع التركيز لنفس الجهاز، أو للبحث لو الجهاز اتشال.

### English
- Desktop and web Excel exports encode control characters in text without losing Arabic text or emoji.
- Opening device details in the dashboard focuses the Back button. Returning restores focus to the device or to device search if the device was removed.

## 1.0.73

### العربية
- التنقل بين صفحات التقارير يحتفظ بتركيز الكيبورد عند حدود الصفحات. أزرار التنقل لها أسماء واضحة لقارئ الشاشة.
- البحث السريع ينقل تركيز الكيبورد لقسم الإعدادات اللي اخترته.
- لوحة الويب تنظّف طلبات الأيقونات الخاصة بالصفوف اللي اختفت بعد تغيير الصفحة أو الفلتر.

### English
- Report pagination keeps keyboard focus at page boundaries. Navigation buttons have readable labels.
- Quick search moves keyboard focus to the selected settings section.
- The web dashboard removes queued icon work for rows removed by pagination or filtering.

## 1.0.72

### العربية
- فلاتر جديدة لحالة الأجهزة وبحث Ctrl+K عن المجموعات وباقات السرعة وقواعد المواقع والطلبات الأخيرة. يقدر المسؤول يغيّر لغة ومظهر تطبيق ويندوز بتأكيد منفصل عن إعدادات المتصفح.
- لو GitHub حدّ طلبات التحديث، بيحاول البرنامج قراءة الإصدار المستقر من صفحة GitHub الرسمية. لو تعذّر التحقق، هيظهر وقت إعادة المحاولة. التحقق من بصمة المثبّت وملف البصمات ما زال إلزاميًا.
- استيراد الأجهزة أو الإعدادات من المتصفح بيحافظ على تعديلات الجروبات وباقات السرعة غير المحفوظة.
- فلتر المحظور على الكمبيوتر بيعرض آخر ١٠ آلاف محاولة محظورة حتى لو بعدها طلبات عادية كتير.
- تحسين التنقل بالكيبورد ومسميات حقول التقارير والمجموعات، وإلغاء تحميل الأيقونات عند إيقافها.
- إعادة التحقق من حالة المحوّل قبل تأكيد إجراءات التوجيه المحلية والحفاظ على إعداد الاستئناف عند فشل الإيقاف.

### English
- Filter by device status and use Ctrl+K to find groups, speed profiles, site rules and recent requests. Administrators can change Windows app language and theme separately from browser preferences.
- When the GitHub API rate limit is reached, check the official stable release page or display the local retry time. Installer digest and manifest checks remain mandatory.
- Protect unsaved browser group and speed edits during device and profile imports.
- Show up to 10,000 blocked attempts even when newer unrelated requests fill the desktop window.
- Improve keyboard navigation and accessibility labels. Cancel queued site icon work on opt-out.
- Recheck routing state for local confirmations and preserve resume settings after a failed stop.

## 1.0.70

### العربية
- يحتفظ برنامج الكمبيوتر بتعديلات المجموعة وباقة السرعة أثناء التنقل بين الصفحات في الجلسة نفسها. إذا تغيّرت الإعدادات في الويب، يمكنك مراجعة المسودة قبل إعادة التحميل.
- يطلب محرر الويب تأكيدك قبل تجاهل تغييرات لم تحفظها، بما فيها إضافة أجهزة إلى المجموعة أو إزالتها.
- يقبل تصدير Excel طلبات بحجم ٤ ميبيبايت كاملة، حتى عند إرسال البيانات على أجزاء.

### English
- Desktop keeps group and speed profile drafts across tab changes in the same session. If settings change on the web, review the draft before reloading.
- Switching web editors asks before discarding unsaved changes, including group membership edits.
- Excel exports accept the full 4 MiB request size, including on chunked uploads.

## 1.0.69

### العربية
- عند إيقاف مراقبة الشبكة ينتظر البرنامج اكتمال معالجة الحزمة الحالية، ويتجاهل الأحداث المتأخرة ومحاولات التشغيل القديمة.
- إذا اختفى جهاز مختار أثناء تعديل مجموعة، يظل ظاهرًا في البرنامج والويب. انتظر عودته أو أزله من الاختيار قبل الحفظ.
- يعرض التقرير بالساعة الفترات الخالية من الاستهلاك حتى عند اختيار الحد الأقصى للفترة.

### English
- Stopping a monitor drains the active packet and bandwidth callbacks. Late events and obsolete startup retries are ignored.
- Both group editors keep unavailable devices visible. Wait for a missing device to return or remove it before saving.
- Hourly reports include empty hours across the entire supported date range.

## 1.0.68

### العربية
- اختر فترة التقرير حسب تاريخ الكمبيوتر المضيف. أضفنا فلاتر للأحداث والجلسات وتنبيهات الحصة في الويب.
- تظهر الجلسة الممتدة بعد منتصف الليل في اليومين، ويحسب إجمالي الوقت الجزء الواقع داخل الفترة فقط.
- يحتفظ التصدير بالأرقام الكبيرة والنص العربي متعدد السطور. اختر XLSX للحفاظ على المعرّفات الطويلة عند فتح الملف في برامج الجداول.
- يحمي استيراد الملف الشخصي من الويب تعديلات DNS غير المحفوظة على الكمبيوتر. حسّنا إغلاق أداة تصنيف المواقع.

### English
- Choose report dates using the host computer’s calendar. Filter web reports by event, session result, quota period and alert level.
- Sessions spanning midnight appear on both days. Connection time totals count only the portion inside the selected range.
- Exports preserve large counters and multiline text. Choose XLSX to keep long identifiers intact in spreadsheet apps.
- Web profile imports protect unsaved desktop DNS edits. Improved shutdown of the site classifier.

## 1.0.67

### العربية
- احفظ اسم نقطة الاتصال وكلمة المرور من البرنامج أو لوحة المسؤول. يتطلب التعديل عن بعد إيقاف المشاركة وتأكيد كلمة مرور لوحة التحكم.
- حد الجلسة خاص بالواي فاي. اكتب صفرًا لإلغائه. تظل حصص الأجهزة مستقلة عنه.
- يعرض تقرير أكثر المواقع طلبًا النتائج لكل الفترة المحددة دون قصر العد على آخر ١٠ آلاف طلب. يبحث فلتر النص في أحدث ١٠ آلاف طلب فقط.
- ابحث عن الصفحات والتقارير والأجهزة باستخدام Ctrl+K في الويب. أضفنا فحص حالة البرنامج وتنزيل الشهادة العامة. تتطلب إجراءات إصلاح الشبكة تأكيدًا على الكمبيوتر.
- حسّنا إغلاق أداة تصنيف المواقع عند توقّف الاستجابة.

### English
- Save the hotspot name and password from the desktop or the administrator dashboard. Stop sharing and confirm the dashboard password before remote changes.
- Session limits apply to Wi-Fi only. Enter zero to disable the limit. Individual quotas still apply.
- Top domains now count the entire selected period. Detail text search covers the latest 10,000 requests.
- Use Ctrl+K to find pages, reports and devices. Check system health and download the public certificate. Network repairs still require local confirmation.
- Improved shutdown when the site classifier stops responding.

## 1.0.66

### العربية
- يعرض جدول طلبات المواقع الأحدث أولًا عند فتحه أو تحديثه يدويًا، بصرف النظر عن حالة الحظر.
- يمكن للمسؤول تصدير الأجهزة والإعدادات واستيرادها بعد المعاينة وتأكيد كلمة المرور. تبقى الصلاحيات الحالية وتبدأ الأجهزة الجديدة مغلقة ما لم تختر استعادة الصلاحيات من الملف.
- أضفنا مراجعة حذف الأجهزة وتصفير العدادات واستعادة الحدود الشهرية وتنظيف السجل من الويب.
- تعرض التقارير الاستهلاك بالساعة وتدعم تصدير النتائج المفلترة إلى Excel.
- يمكن إدارة التشغيل مع ويندوز وتنزيل التحديثات من الويب. يظل تأكيد التثبيت على الكمبيوتر.

### English
- Site requests open and refresh newest first, independent of block status.
- Administrators can export and review device or profile imports and confirm with a password. Access is preserved and new devices stay off unless restoring access explicitly.
- Review device removal, counter resets, monthly limit recovery and history cleanup from the dashboard.
- View hourly usage and export filtered results to Excel.
- Manage Windows startup and update downloads from the dashboard. Confirm installation on the PC.
- Browser language and theme stay local. Administrators can change the Windows language and theme separately after confirmation. Use Ctrl+K to find groups, speed profiles, site rules and recent requests.
- If GitHub rate-limits an update check, RoutePilot tries the official release page. When it cannot verify the asset, wait until the displayed retry time. For older versions, open [the latest release](https://github.com/ahmed0elshafey0/Hotspot-Manager/releases/latest) and compare the installer SHA-256 with SHA256SUMS.txt and the GitHub asset digest.

## 1.0.65

### العربية
- يتوزع الاستهلاك على اليوم الصحيح عند منتصف الليل، ويظل التصفير الشهري منفصلًا عن سجل التقارير ودورات المجموعات المختلفة.
- تتطابق حدود السرعة المشتركة والفردية مع السرعة المعروضة بعد نفاد الحصة.
- يمكن للمسؤول تعديل إشعارات ويندوز وتفضيلات جلب الأيقونات من لوحة الويب.
- يستطيع مسؤول الويب تصفير استهلاك المجموعة وحذف المجموعة أو الباقة غير المستخدمة. يمكن تعديل الرصيد الإضافي للدورة من الويب.
- يمنع البرنامج حفظ تعديلات الحساب القديمة ويعيد فحص الجلسة قبل حفظ الصلاحيات وكلمات المرور.
- تستبعد فلاتر المواقع عناوين الشبكة المحلية من حظر عناوين الإنترنت.

### English
- Split usage at local midnight and preserve monthly resets across report writes and custom group cycles.
- Use the same post-quota speed calculation for shared limits and device displays.
- Web admins can change Windows notifications and site icon preferences.
- Web admins can reset group usage and delete groups or unused profiles. Group editors can set extra data for this cycle.
- Reject stale account changes and recheck sessions before saving permissions and passwords.
- Exclude private DNS results from website IP blocks.

## 1.0.64

- تتغير عروض الأعمدة وأحجام النصوص مع عرض جداول ويندوز، وتظل حالة الاتصال والحصة على سطر واحد. يحتفظ الجدول بترتيبك أثناء التحديث حتى تغادر الشاشة.
- يقرأ اكتشاف الأجهزة جدول الجيران مباشرة من ويندوز حسب كارت الشبكة المحدد، بدون تشغيل arp.exe.
- تُحفظ حركة الجلسة مع دفعة الاستهلاك وتُنسب إلى الاتصال الأصلي حتى بعد إعادة الاتصال.
- Windows tables scale columns and text to fit. Connection and quota values stay on one line. Refreshes preserve the chosen sort until you leave the view.
- Device discovery reads the Windows neighbor table by interface index without launching arp.exe.
- Session traffic commits with usage reports and stays with the original connection across reconnects.

## 1.0.63

- يحفظ RoutePilot إجماليات الأجهزة والحصص معًا ويستكمل الحفظ عند التشغيل إذا توقف البرنامج أثناء نقل الملفات.
- يستعيد دفعة تقارير الاستهلاك المحفوظة مرة واحدة حتى لو توقف البرنامج بعد تسجيلها في قاعدة البيانات.
- RoutePilot now saves lifetime traffic and quota counters together and completes interrupted file replacement on startup.
- Saved usage batches can be replayed on restart without counting an already committed batch twice.

## 1.0.62

- تظهر الأجهزة غير المعروفة في قسم منفصل بعد الأجهزة المسماة. اضغط السهم لإخفائها أو إظهارها. يبدأ القسم مفتوحًا ويُحفظ الاختيار على الكمبيوتر وفي كل متصفح على حدة.
- يظهر رقم الحصة مباشرة على الشريط ويتغير لون النص عند حدود الجزء الممتلئ.
- Unknown devices appear below named devices. Use the arrow to collapse or expand the section. It starts expanded and remembers your choice on the desktop and separately in each browser.
- Quota labels sit directly on the bar with contrasting text on either side of the fill.

## 1.0.61

- شريط الحصة ظاهر في النظرة العامة وجدول الأجهزة على ويندوز والويب. يظهر استهلاك حصة الجهاز أولًا، ثم حصة المجموعة إن وجدت. عند عدم تحديد حد، يعرض الشريط المحايد ∞ واستهلاك الشهر بدون نسبة تقديرية.
- يبدأ تحديد حصة جديدة باختياري GB وMonthly. لا يُفرض حد تلقائيًا وتبقى الحصص المحفوظة بوحداتها ودوراتها الحالية.
- Overview and Devices keep quota bars visible on desktop and web. Individual quotas take precedence over shared quotas. Without a limit, a neutral bar shows ∞ and monthly usage without a percentage.
- New device quota editors default to GB and Monthly. Existing limits, units and cycles are preserved. No quota is applied until saved.

## 1.0.60

- يظهر استهلاك الأجهزة والمجموعات في شريط بارتفاع 30 بكسل والنسبة في المنتصف. يتغير اللون من الأخضر إلى البرتقالي عند 50% وإلى الأحمر عند 80%.
- تتحدث قائمة الأجهزة وتفاصيل الجهاز المفتوح تلقائيًا عند تغيّر الاتصال والاسم والسرعة والحصة والمجموعة. تحتفظ الصفحة بالبحث ومسودات التعديل.
- يمكنك اختيار MB أو GB من الويب. عند تعارض التعديلات، راجع القيم قبل الحفظ. أغلق محرر المجموعات على الكمبيوتر قبل حفظ مجموعة أو باقة من الويب.
- أدخل كلمة مرور خاصة بك عند إعداد نقطة الاتصال لأول مرة أو بعد إعادة ضبط التوجيه. تبقى كلمات المرور المحفوظة كما هي. غيّر كلمة المرور إذا كنت تستخدم القيمة الافتراضية القديمة.
- لم يعد تجاوز الكوتة دفعة واحدة يولّد تحذيرًا متأخرًا بقرب النفاد.
- أعد تحميل صفحات لوحة التحكم المفتوحة بعد الترقية لتعمل أوامر الأجهزة الجديدة.

- Device and group quota bars are now 30 pixels tall with centered labels, green below 50%, orange from 50% and red from 80%.
- The dashboard refreshes device cards and open details in place as connectivity, names, rates, quotas and membership change. Search and pending edits stay in place.
- Choose MB or GB in the quota editor. Conflicting edits require review. Close the desktop group editor before saving a group or profile from the browser.
- Choose a hotspot password at first setup or after resetting routing. Saved credentials are preserved. Change your password if you still use the previous default.
- Crossing the entire allowance in one sample no longer raises a late near-limit warning.
- Reload open dashboard tabs after upgrading to use the new device commands.

## 1.0.59

- عند انتظار المسار المحفوظ يظهر مؤشر للمحاولة في التطبيق والويب. يمكنك إلغاء الانتظار دون تعطيل استعادة الجلسات القادمة.
- يتحقق مؤشر Ethernet من حالة الكارتين بالإضافة إلى تسجيل المشاركة في ويندوز. يظل إيقاف المشاركة متاحًا عند انقطاع الكابل.
- حدّث صفحة الويب بعد الترقية. تُرفض أوامر المشاركة القديمة إذا تغيّر الكارت حتى لو احتفظ بنفس الاسم.
- Desktop and web now show pending recovery. Cancel retry skips this saved start without disabling future restores.
- Ethernet status checks both live links and the configured ICS pair. Stop remains available if the link drops.
- Reload the dashboard after upgrading. Sharing commands now require a current route confirmation, including when a replacement adapter has the same name.

## 1.0.58

- عند انقطاع استيراد الأجهزة أو الملف الشخصي، يراجع البرنامج حالة العملية عند التشغيل ويستعيد ملفات الصلاحيات والاستهلاك والكوتة إذا لم يكتمل الحفظ.
- لو تعذر تحميل صلاحيات الأجهزة بعد نقلها للملف المستقل، تظل الأجهزة مغلقة ويظهر تنبيه في البرنامج ولوحة الويب. راجع السماحات قبل إعادة تشغيل المشاركة.
- RoutePilot checks interrupted device and profile imports before loading policies. If the database transaction did not commit, it restores the previous access, traffic and quota files.
- Unreadable or missing independent permissions no longer revive approvals from marked traffic snapshots. Review device access on the desktop or web dashboard if a startup warning appears.

## 1.0.57

- اختر كلمة مرور جديدة من 8 إلى 128 حرفًا عند تفعيل الويب لأول مرة أو تغيير كلمة المرور. لو كنت تستخدم كلمة المرور الافتراضية القديمة، افتح «عن التطبيق ← لوحة الويب» على الكمبيوتر، ثم عيّن كلمة مرور جديدة وفعّل الويب. كلمات المرور المخصصة المحفوظة ما زالت تعمل.
- تعيد لوحة الويب التحقق من الجلسة عند تنفيذ أوامر سطح المكتب. لا تُنفّذ الأوامر المنتظرة إذا انتهت الجلسة أو أُلغيت.
- فلتر الأجهزة المسموح لها سابقًا متاح على الويب للمراجعة اليدوية. تُحدّث بطاقات الأجهزة حالة الإنترنت أثناء عرضها. تعرض النظرة العامة شريط الحصة الفردية أو حصة المجموعة بألوان أوضح.

- New web passwords require 8–128 characters. If you previously used the factory password, set a new one locally in About → Web dashboard and enable web again. Existing custom passwords still work.
- Queued dashboard commands recheck session validity when they reach the desktop.
- Review previously allowed devices on the web without automatically enabling them. Access controls refresh with device data. Overview shows vivid quota bars and labels shared allowances when there is no individual limit.
- يستطيع المسؤول تغيير مهلة الخمول وعمر الجلسة وخيارات التذكر والتجديد من الويب بعد تأكيد كلمة المرور. يتطلب الحفظ تسجيل الدخول مجددًا.
- يحفظ التطبيق إلغاء السماح قبل حذف الجهاز ويوقف الحذف عند فشل الحفظ.
- Administrators can confirm their password to change session limits and renewal settings from the dashboard. Saving signs everyone out.
- Device removal now saves access revocation before deleting history and stops if saving fails.


## 1.0.56
- تُحفظ اختيارات الإنترنت للأجهزة بشكل مستقل عن عدادات الاستهلاك. تظل الأجهزة الجديدة مغلقة، ولا تمنح التقارير أي صلاحية تلقائيًا.
- من الأجهزة اختر «مسموح سابقًا · مغلق الآن» لمراجعة الأجهزة التي كان آخر قرار مسجّل لها هو السماح. فعّل يدويًا الأجهزة التي تثق بها فقط.
- شريط الحصة بألوان أوضح في النظرة العامة. تظهر نسبة المجموعة عند غياب حد فردي، والاستهلاك الشهري عند غياب الحدين. تظهر حقول البحث افتراضيًا ويمكن طيّها.

- Device access choices are stored independently of traffic counters. New devices stay OFF. Existing valid choices migrate on upgrade.
- Devices → Previously allowed · now OFF lists devices whose latest retained access event was an approval. Review and enable trusted devices individually. History never authorizes access.
- Overview shows brighter quota bars, with a labeled shared percentage when no device limit applies and monthly usage when neither limit exists. Toolbar searches start open and remain collapsible.

## 1.0.55

## العربية

- عند ظهور خطأ إشعارات ويندوز 0x80040201، يراجع RoutePilot حالة المشاركة على الكارتين. ينتظر التغيير المتأخر ويعيد طلب التفعيل مرة واحدة إذا ظلت الحالة كما هي.
- إذا استمر الخطأ أثناء التشغيل اليدوي، قد يظهر خيار «إصلاح مشاركة الإيثرنت». بعد موافقتك يزيل المشاركة الناقصة على الكارتين المختارين ويعيد تشغيل SharedAccess عند عدم وجود مشاركة نشطة. قد يتوقف اتصال الشبكات الافتراضية مؤقتًا. لا يُنفّذ هذا الإصلاح أثناء الاستعادة التلقائية أو من الويب.
- يتحقق البرنامج من إيقاف المشاركة على الكارتين قبل إنهاء المراقبة.

## English

- On Windows notification error 0x80040201, RoutePilot checks the selected ICS roles, waits for delayed changes and retries activation once if the state stays unchanged.
- Persistent failures during desktop startup can offer **Repair Ethernet sharing**. With explicit confirmation, this clears incomplete sharing on the selected pair and restarts SharedAccess only when no share is active. Virtual networks may briefly disconnect. Automatic recovery and web requests cannot invoke this repair.
- Shutdown checks that sharing is disabled on both adapters before closing monitoring.

## 1.0.54

## العربية

- عند تشغيل مشاركة الإيثرنت أو استعادة المسار المحفوظ، يُكمل RoutePilot الطرف الناقص إذا كان الطرف النشط يطابق الكارت المختار ودوره.
- ينتظر البرنامج تأكيد ويندوز للطرفين قبل ضبط البوابة. إذا تغيّرت المشاركة أثناء التأكيد أو كان هناك تعارض مع مسار آخر، يتوقف التشغيل لحماية الاتصال القائم.

## English

- Ethernet startup and saved route recovery now complete a missing Windows ICS role when the existing role matches the selected adapter.
- RoutePilot waits for Windows to confirm both roles before configuring the gateway. It stops startup if sharing changes during confirmation or conflicts with another route.

## 1.0.53

## العربية

- استعادة إجمالي الشهر وعدادات الأجهزة غير المتصلة من سجل الشهر المتاح عند غياب الأرقام، مع مراعاة التصفير اليدوي وعدم جمع الاستهلاك مرتين.
- إذا لم توجد حصة للجهاز، تعرض خانة الاستهلاك كمية الإنترنت المستخدمة هذا الشهر. مع الحصة يظهر الشريط والنسبة.
- تحديث إجمالي الشهر عند استيراد نسخة أجهزة، حتى لو استُوردت مرتين.

## English

- Rebuild missing monthly totals and offline device usage from retained current-month records. Respect manual resets and avoid double counting.
- Display monthly WAN usage in device tables when no individual allowance exists. Configured quotas retain the percentage bar.
- Refresh monthly totals after device imports without counting repeated imports twice.

## 1.0.52

## العربية

- تقليل ضغط تسجيل زيارات المواقع على الذاكرة وواجهة ويندوز. تظهر أعداد التسجيلات الفائتة عند تمرير المؤشر فوق حالة المراقبة.
- منع تداخل تحديثات السرعة. عند توقف التقاط الحزم بشكل مفاجئ يطلب البرنامج إيقاف المشاركة التي يديرها حتى لا تستمر بحصص مجمدة. راجع حالة Npcap وأعد تشغيل المشاركة.
- تحسين إغلاق لوحة الويب وخدمة DNS. عند اكتشاف تلف في ملفات الحالة يُحفظ الأصل بامتداد .invalid إن أمكن وتتوقف الاستعادة التلقائية في ذلك التشغيل.

## English

- Bound and batch domain updates to reduce memory and UI load. Hover over the meter for skipped event counts.
- Serialize bandwidth ticks. Unexpected capture loss triggers a request to stop managed sharing to avoid frozen quotas. Check Npcap and restart sharing.
- Improve DNS and dashboard shutdown. Preserve a copy of structurally damaged state as .invalid when possible and skip automatic routing during that launch.

## 1.0.51

- تجميع أدوات البحث بجوار الجداول وإظهار حقولها عند الطلب. البحث في أجهزة الحظر منفصل عن إضافة جهاز، ويُمسح الفلتر عند فتح الإضافة.
- تبسيط اختيار أيام وساعات الحظر المجدول، وإضافة تلميحات للبحث واختيار الأجهزة ومحولات الشبكة.
- تحسين تمرير الصفحات بعجلة الماوس فوق القوائم، وتنسيق تبويبات التقارير، وتوضيح حالة الاتصال بالأخضر والأحمر في المظهرين الفاتح والداكن.

- Table search tools now expand on demand. Device blocks separate search from adding a device and clear the filter when switching to Add.
- Simplified day and hour selection for scheduled blocks and added hints for searches, devices and network adapters.
- Improved mouse wheel scrolling over nested lists, refined report tabs and made online and offline colors clearer in light and dark themes.

## العربية

- ملخص التحديث في سطر واحد وتفاصيل اختيارية. أيقونات محلية لخدمات ChatGPT وGoogle وMicrosoft ونطاقاتها الفرعية، وحرف ملوّن عند غياب الصورة.
- سهم رجوع أحمر إلى الأجهزة وجدول أعضاء مطابق لتنسيق جداول الأجهزة. يعرض ملخص المجموعة الاستهلاك والحد بنفس وحدات الأجهزة، وتظهر القيم بالميجابايت عند تمرير المؤشر. لكل من المجموعة والجهاز نسبة تخص حدّه.
- اضغط وسط قائمة الأجهزة واكتب الاسم أو IP أو MAC لتصفية النتائج. البحث متاح في المجموعات وقواعد الأجهزة والتقارير ولوحة الويب.
- قلّت مدة التوقف بين دفعات البيانات عند تحديد السرعة. يراعي المحدد ترويسات الحزم ضمن هامش محدود، وتظل الكوتة محسوبة على كامل حركة الإنترنت المرصودة.
- عند تفعيل استعادة الجلسة، ينتظر البرنامج الكروت الأصلية ويعيد المحاولة في الخلفية بعد تأخر ويندوز أو فشل مؤقت. الإيقاف اليدوي يظل محفوظًا. لا يتم استبدال مسار مختلف نشط في ويندوز.

## English

- One-line update summary with expandable notes. More offline service icons including ChatGPT, Google and Microsoft subdomains, with a colored initial for missing images.
- A red arrow returns to devices. Group members use the Devices table style. Usage and allowance use the same units as device rows. Hover for MB. Each percentage uses its own allowance.
- Click the middle of a device picker and filter by name, IP or MAC. Search is available on desktop and web.
- Shorter rate-limit pauses and bounded header compensation target better bulk throughput. WAN quotas still count full captured frames.
- With session restore enabled, RoutePilot retries the original adapters and gateway in the background. Manual stops and conflicting Windows routes are respected. Logon tasks that directly launch the installed program can retry a failed process three times, one minute apart.

### Restoring an active route

Enable **Start RoutePilot with Windows** and **Restore previous routing session**. The first starts the app at sign-in. The second reopens the last successful route when the app starts after Exit, restart, crash or upgrade. Keep the same Windows user and adapters. A saved hotspot password requires that user's Windows data protection key. Changing a route control cancels the current retry loop. Disabling restoration or explicitly stopping sharing clears the saved request. Startup errors appear in Routing. Portable installs can still require Windows elevation.

The speed setting targets bulk application traffic. The rate budget discounts no more than 6% of a frame for headers and opens after about 30 ms of credit at typical broadband speeds, subject to timer and filter latency. Synthetic checks measure admitted data. Actual TCP throughput depends on packet loss, retransmissions and link capacity.

### 1.0.49

## العربية

- من «الأجهزة ← الباقات والمجموعات» اختر باقة وفعّل مشاركة السرعة لو عايز حدًا واحدًا لكل الأجهزة. يظل حد الجهاز الأقل ساريًا. ابحث بالاسم أو IP أو MAC وأزل أي عضو من الجدول.
- يتجمع استهلاك الأعضاء للدورة الحالية عند الحفظ. بعد نفاد حصة المجموعة تستمر الخدمة بسرعة قابلة للضبط، افتراضيًا 1 ميجابت للتنزيل و0.5 للرفع. نفاد حصة الجهاز يقطع الإنترنت.
- كوتة الجلسة العامة تخص نقطة اتصال Wi-Fi فقط. يعرض المراقب نقل LAN المرصود منفصلًا عن سرعة الإنترنت واستهلاكه.
- يَستعيد البرنامج العدادات المحفوظة عند العودة إلى شهر سابق. لاسترداد أرقام فقدتها نسخة قديمة استخدم «الأجهزة ← الكوتة ← استعادة الشهر». تعتمد النتيجة على التقارير المتبقية وقد تشمل نقلًا محليًا قديمًا.
- يعرض زر الخروج تقدم الحفظ وإيقاف المشاركة مع الاحتفاظ بألوان الواجهة.

- بعد تغيّر ساعة النظام يعيد التطبيق فحص المشاركة ومزامنة الكوتة وقواعد المواقع. يمكن أن يؤدي تغيير التاريخ إلى انتهاء جلسات المواقع وشهادات HTTPS خارج التطبيق.

## English

- Find devices by name, IP or MAC and remove members in the group table. Enable shared WAN speed to pool a profile across members. Individual caps still apply.
- Saving a group includes members’ current-cycle usage. Set reduced download and upload speeds after the allowance runs out (defaults 1 and 0.5 Mbps). Individual quotas still disconnect.
- The global session limit applies only to Wi-Fi hotspot output. Monitor shows observed LAN traffic separately. Transfers that bypass the sharing adapter cannot be measured.
- Returning to a saved calendar period restores counters. Devices → Quota → Recover month can recover legacy losses from retained reports. Older records may include LAN bytes and manual resets may be reversed.
- Exit shows progress while preserving the theme and keeping Ethernet shutdown off the UI thread.
- Clock jumps trigger a route check and refresh device permissions, quota periods, DNS filters and reporting timers. Browser session expiry is controlled by browsers and websites.

### 1.0.48

- Reports now use a single tab strip. Open Filter to search or choose a date range. The button shows how many filters remain active when collapsed.
- Search devices by name, IP or MAC in Overview, report device selection and the combined website rule picker.
- Groups and Speed profiles have separate editors. Profile choices show names and speeds. Shared allowance settings appear when enabled.
- The update notice has balanced margins. Future updates show verification, sharing shutdown and installer launch progress. Verification runs before sharing stops.
- شريط موحّد للتقارير وفلاتر قابلة للطي، وبحث مدمج عن الأجهزة، وفصل المجموعات عن باقات السرعة، وتوضيح مراحل تثبيت التحديثات.

### 1.0.47

- الإعدادات الافتراضية للتثبيت الجديد هي الإنجليزية وثيم RedWood، والتشغيل مع ويندوز في نافذة ظاهرة، واستعادة المشاركة والبوابة والعمل في الخلفية وجلب أيقونات المواقع. تحتفظ الترقية باختياراتك المحفوظة.
- تُحفظ جلسة المشاركة عند نجاح التشغيل. اختر Profiles & groups من تبويبات Devices. تجد رابطَي LinkedIn وGitHub تحت «عن المطور».
- تعرض الجداول الأيقونة في عمود منفصل. قد يرى الموقع ومحلل DNS طلبات الأيقونات. يمكن تعطيل الجلب من إعدادات التطبيق.

New installations use English and RedWood, start visibly at logon, restore the previous route, recover the Ethernet gateway, close to the tray and fetch icons. Existing saved preferences take precedence. A successful start saves the route immediately for crash recovery. Stop or reset cancels automatic restoration.

### Site icons

Desktop tables have dedicated icon columns. Reports also show an icon for today's top domain. Common brands are [bundled locally](Assets/Sites/README.md). Other icons use the local cache or a colored initial when no image is available. Direct HTTPS fetching is on by default for new installations. Displayed sites and DNS resolvers may see these requests. Turn it off in About → Startup & Background. Only public IPv4 destinations without redirects are eligible. RoutePilot accepts size-limited PNG files and PNG or uncompressed 32-bit frames in ICO files.

### التغييرات في 1.0.45

- اضغط Ctrl+K في النافذة الرئيسية للبحث عن الأجهزة والعناوين والإعدادات والمجموعات والباقات والقواعد والتقارير والنطاقات ضمن أحدث ١٠٠٠ طلب. اختر بالأسهم وافتح النتيجة بمفتاح Enter. تظل فلاتر التاريخ والأجهزة في التقارير سارية.
- افتح خريطة الشبكة من المراقبة في ويندوز أو من التوجيه على الويب لعرض المصدر والبوابة والمخرج والأجهزة المسجلة. اضغط على جهاز لمراجعة تفاصيل الاتصال والاستهلاك والحصة والباقة والمجموعة. تظهر سياسة السماح بشكل مستقل عن حالة اتصال الجهاز.
- ابحث بالاسم أو العنوان أو المجموعة، واعرض المتصلين فقط، واستخدم التكبير والسحب والاحتواء والتحديث. الخريطة منطقية والأيقونات تقديرية من الأسماء. لا ترسل الخريطة طلبات اكتشاف ولا تستنتج التوصيلات المادية.

### Logical network map

- Press Ctrl+K in the main window to find devices, addresses, settings, groups, speed profiles, rules, reports and domains from the latest 1,000 requests. Use arrow keys and Enter to open a result. Existing device and date filters remain in effect for reports.
- Open Network map from Monitor on Windows or Routing on the web to view the source, gateway, output and recorded devices. Select a device for connection details, usage, quota, profile and group. Access policy is shown separately from online status.
- Search by name, address, group or profile. Filter online devices, zoom, pan, fit and refresh. The logical view uses name-based icon hints. It sends no discovery requests and does not infer physical wiring.

### التغييرات في 1.0.44

- من «حول» يمكنك تفعيل تنزيل التحديثات تلقائيًا عند تشغيل البرنامج. الخيار معطّل افتراضيًا ويستلزم فحص التحديثات عند التشغيل. التثبيت يدوي فقط. يظهر تنبيه تحت الشعار يفتح قسم التحديثات بعد التحقق من SHA-256، ويستمر بعد إعادة التشغيل حتى دون اتصال.
- يعرض التنزيل الحجم والسرعة بوحدات KB وMB، والوقت المتبقي بالساعات والدقائق والثواني. تُحفظ الملفات في `%ProgramFiles%\RoutePilot\Updates`.
- يميّز سجل المواقع الحالات بلون النص في ويندوز والويب. الأحمر للحظر أو تطبيق الفلتر، والبرتقالي لمطابقة قاعدة، والرمادي للرصد والحالات غير المعروفة، والأخضر للسماح إذا وُجد دليل. طلب DNS وحده لا يؤكد فتح صفحة.
- يدعم تقرير الويب الجمع بين الحالة وطريقة الرصد والبحث. تظهر عناوين IP المسجلة وقت الرصد في التقارير وملفات CSV. تحتفظ السجلات السابقة ببياناتها ويظل العنوان فارغًا عند غيابه.

### Site requests

- In About, opt into automatic startup downloads. Enabling this also enables startup checks. Installation still requires confirmation. A clickable notice below the logo shows when a verified installer is pending. The app rechecks its SHA-256 on restart, including offline.
- Download progress switches between KB and MB for sizes and rates, with hours, minutes and seconds remaining. Verified downloads are stored in `%ProgramFiles%\RoutePilot\Updates`.
- Site request status uses text colors on Windows and web. Red marks blocking or filter application, orange a rule match, gray an observation or unknown result, and green an explicit allow result if available. DNS alone never confirms a page visit.
- Combine outcome, detection method and search in web reports. Reports and CSV include the IP observed at the time of the request when available. Existing history is preserved without guessing missing addresses.

### التغييرات في 1.0.43

- من إعدادات لوحة الويب يستطيع المدير إنشاء حسابات وتعطيلها وتغيير كلمات المرور. يحتاج الحساب الجديد إلى ٨ أحرف على الأقل. لا تُنشأ حسابات إضافية تلقائيًا. ينتهي دخول الحساب عند تعديله.
- المشغّل يدير الأجهزة والباقات والمجموعات، ويمكن منحه إدارة قواعد المواقع. المشاهد يطّلع على الشبكة والتقارير فقط. حساب العميل يرى ملخص جهاز واحد يحدده المدير.
- من تبويب الأجهزة يمكن تعديل باقات السرعة والمجموعات وربط الأعضاء وتفعيل الحصة المشتركة والترحيل اختياريًا. يبقى الاستهلاك السابق في مجموعته. أغلق محرر المجموعات على الكمبيوتر وحدّث الصفحة قبل إعادة المحاولة عند تعارض التعديلات.

### Web accounts and group management

- Administrators can add, edit and disable accounts in dashboard settings. New accounts require at least eight characters. No extra accounts are created automatically. Editing an account ends its sessions.
- Operators manage devices, speed profiles and groups, with optional website rule access. Viewers have read-only network and report access. Clients see only their assigned device summary. The server enforces permissions.
- Use Devices to manage profiles, group membership and optional shared monthly limits and rollover. Usage follows current members. Close the desktop group editor and refresh before retrying conflicting edits.

### التغييرات في 1.0.42

- تستمر جلسة لوحة الويب بعد إعادة تحميل الصفحة أو فتح تبويب جديد. يتيح خيار «تذكرني» العودة بعد إغلاق المتصفح ضمن مهلة الجلسة. يمكن حفظ اسم المستخدم وحده.
- من إعدادات جلسات الويب على الكمبيوتر اضبط مهلة الخمول (١٠ دقائق افتراضيًا) والعمر الأقصى (١٢ ساعة افتراضيًا). أعد تفعيل الويب لتطبيق التغيير. لا تجدّد طلبات التحديث التلقائي مهلة الخمول.
- تعرض الجلسات النشطة توقيت الدخول وآخر تفاعل والانتهاء. يمكن إنهاء جلسة واحدة أو كل الجلسات الأخرى. ينتهي الدخول عند تغيير كلمة المرور أو توقف الخادم أو تغيّر عنوان جهاز الإدارة.

### Web sessions

- Dashboard login survives refresh and reopening a tab. Remember me keeps a secure cookie across browser restarts within the session limits. Remember username is independent.
- Desktop session settings default to 10 idle minutes and 12 hours maximum. Enable web again to apply changes. Background refresh does not renew an idle session.
- Review login, last activity and expiry times. End one session or all others. Changing the password, stopping the server or changing the client IP requires signing in again.

The browser uses Secure, HttpOnly, SameSite=Strict host-only cookies. The server checks the origin, JSON content type, client subnet, session address and expiration. Only enable Remember me on a private device. Browser session restore can retain session cookies. Use Sign out to invalidate the session immediately. The dashboard does not put passwords or session tokens in Web Storage. Your browser password manager is independent.

Use About → Web → Session settings. Choose a suggested timeout or type 1–1440 minutes, and a lifetime of 1–168 hours. Renewal requires interaction. Turning off idle logout keeps the absolute limit. Changing settings and enabling web again ends current sessions. A server restart revokes all sessions.


### التغييرات في 1.0.41

- افتح «المراقبة» من صفحة التوجيه لعرض بيانات المحوّلات ومعدلات النقل واستهلاك المعالج والذاكرة والأجهزة الأكثر استخدامًا. تُحسب مدد الاتصال والانقطاعات أثناء فتح النافذة.
- تظهر تنبيهات عند رصد عدة أجهزة بعنوان IPv4 واحد، وتسجَّل تغييرات عناوين الأجهزة في الأحداث. لا يجري التطبيق مسحًا نشطًا للأجهزة.
- اختبارات ICMP وDNS اختيارية وتتوقف بإغلاق النافذة. لا يثبت غياب الرد انقطاع الإنترنت. يستبعد التقرير النصي عناوين الأجهزة وأسماءها وبيانات الدخول.

### Network monitor

- Open Monitor in Routing to see adapter details, throughput, process CPU and memory, and top monthly clients. Uptime and outage observation cover the open window.
- Flag duplicate IPv4 observations and record client IP changes in Events. No active client scanning.
- Optional ICMP and DNS checks stop when the monitor closes. Missing ICMP responses alone do not establish an outage. Text diagnostics omit names, addresses and credentials.

The rolling traffic graphs use metered client samples, not aggregate adapter counters. CPU and RAM refer to RoutePilot. Established TCP connections refer to the host. Internet availability comes from Windows connectivity status, which may use another uplink. Address changes and duplicate warnings use observed clients only.

Active probes are off each time the window opens. Enabling checks sends ICMP to 1.1.1.1 and, when known, the upstream gateway, and performs a system lookup for example.com every 30, 60 or 300 seconds. Loss uses the last 30 Internet probes. Jitter is the mean absolute difference between successive successful replies. DNS may be cached. Gateway replies can be filtered. No repair, DHCP server or WAN change is made.


### التغييرات في 1.0.40

- من الأجهزة افتح «الباقات والمجموعات» لإنشاء مجموعات واختيار أعضائها. لا ينضم أي جهاز تلقائيًا. يمكن تطبيق باقة سرعة على أكثر من مجموعة، ويظل الحد الأقل بين الجهاز والباقة هو الساري.
- الحصة الشهرية المشتركة اختيارية. اختر يوم التجديد، وأضف رصيدًا للدورة الحالية أو رحّل المتبقي من الحصة الأساسية مرة واحدة. يتقاسم الأعضاء عدادًا واحدًا. الانتقال بين المجموعات لا ينقل استهلاكًا سابقًا.
- تعرض لوحة الويب الاستهلاك والتجديد وحدود السرعة الفعلية. تتضمن النسخة الاحتياطية الكاملة المجموعات والباقات. لا تغيّر استعادة نسخة قديمة مجموعاتك الحالية.

### WAN and LAN

The LAN meter counts observed client IP frames once, including client-to-client frames, local adapter addresses, downstream prefixes, private, link-local and multicast endpoints. Private routed services are treated as local. Only WAN contributes to usage, bandwidth policing and allowances. The live LAN graph and total cover the current session. IP forwarding rate windows require a discovered client IP. A device access block still uses MAC filters. Old usage records cannot be split retroactively. Moving the clock selects a period without changing timestamps of traffic already observed.

### Profiles and shared monthly allowances

- Open Devices → Profiles & groups to create groups and assign members. Devices stay ungrouped until assigned. Reuse a speed profile across groups. The lower nonzero device or profile cap wins.
- Optional monthly shared allowances support a renewal day, current-cycle top-ups and one cycle of base allowance rollover. New members bring calendar usage for day 1 or retained reports for other renewal days. Removing a device removes its contribution.
- The dashboard shows membership, consumption, renewal and effective caps. Full profile backups include groups and profiles. Importing an older backup preserves existing groups.

A speed of zero is unrestricted in that direction. The profile editor saves reusable bandwidth limits. Save the group to assign the selected profile. All members retain their individual settings, manual blocks, quotas and website restrictions. This version supports monthly group cycles. Use the device controls for individual session, daily and weekly limits. Group usage includes prior consumption this cycle, including when shared enforcement is off. Re-enabling the cap checks that same cycle's usage. Reset only if you want to forgive it. Values marked MB use 1,048,576 bytes. Day 31 falls on the last day of shorter months.

Group speed changes on the next policy sync. Sharing sets one aggregate cap per direction and does not guarantee equal shares. This is packet policing. WFP activation delay, packet capture loss and process interruption can affect the observed total. Desktop and web share the same group policy. Full profile import replaces groups only when the file includes them. Device-only exports do not include group membership.


### التغييرات في 1.0.39

- أصبح محرك القياس والسياسات مكتبة مستقلة عن واجهة ويندوز. يمنع قفل مشترك تشغيل محرك ثانٍ في جلسة أخرى. لا يثبّت هذا الإصدار خدمة ويندوز، ويظل الخروج الكامل مختلفًا عن التصغير إلى منطقة الإعلام.
- خيار استعادة بوابة إيثرنت معطّل افتراضيًا. عند تفعيله يحاول البرنامج استعادة العنوان المحفوظ فقط إذا أعاد ويندوز العنوان إلى 192.168.137.1 على نفس وصلة ICS الخاضعة للمراقبة. لا تستهدف الاستعادة العناوين اليدوية الأخرى.
- تحسّن احتساب الكوتة عند تعدد عينات الجهاز داخل الدفعة، وقياس السرعة بعد تأخّر المؤقت، ومعالجة ردود DNS التي تأتي سجلاتها بترتيب مختلف، بما يشمل YouTube.

### Stability and architecture

- Metering and policy code now build independently of WPF. A machine-wide guard prevents a second engine across sessions. This release keeps the interactive host and installs no Windows service. Use the tray to keep managing traffic.
- Optional Ethernet gateway recovery is off by default. When enabled it only attempts to restore a saved address after an observed reset to the sole 192.168.137.1/24 address on the original monitored ICS pair.
- Improved quota accounting for multiple samples per device, speed measurement after delayed ticks, and DNS correlation for out-of-order records and YouTube.

Build RoutePilot.Core with .NET 8 using `dotnet build Engine/RoutePilot.Core.csproj`. The desktop and traffic tests now reference the same assembly. Windows capture, WinRT tethering and ICS remain Windows-only. DPAPI credentials, desktop notifications and the stored session belong to the interactive user. No account, service or new firewall exception is created by this change.

Use automatic gateway recovery only for a dedicated downstream adapter. Disable it in About → Startup if needed. It requires the original adapter index, active monitoring, verified ICS pairing, a static Windows default address with no competing route or other configured IPv4, and the existing subnet checks. A second drift within a minute follows the existing stop path. It never enables a separate NAT. Packet policing still drops traffic, so application throughput depends on retransmissions. DNS correlation cannot guarantee blocking through encrypted tunnels.


### التغييرات في 1.0.38

يدعم التشغيل مع ويندوز المسارات المخصصة مع طلب موافقة المسؤول. تظهر حالة التوجيه بين استهلاك الشهر والخروج. في لوحة الويب استخدم «تغيير كلمة المرور» لإنهاء الجلسات بعد تغييرها، وتصفّح قواعد الحظر العامة والمجدولة والخاصة بالأجهزة في تبويبات مستقلة. لإزالة تحذير HTTPS استخدم شهادة خادم موثوقة لعنوان IP المحدد في المخزن الشخصي للمستخدم الحالي، مع مفتاحها الخاص. يجب أن تثق الأجهزة المتصلة بالجهة المصدرة. عند استخدام الشهادة المحلية قارن بصمتها بما يعرضه التطبيق قبل إدخال بياناتك.

### Overview

Windows x64 WPF app for Wi-Fi hotspot and Ethernet Internet Connection Sharing, device management, usage quotas, and reports.

Build a self-contained version with `Scripts\Publish-Standalone.cmd`. Build the installer with `Scripts\Build-Installer.cmd` after installing .NET 8 SDK and Inno Setup 6.1 or later on the build PC.

Per-device packet metering requires Npcap via SharpPcap. Setup checks the Npcap driver service registration and x64 capture DLLs. If missing, interactive Setup downloads Npcap 1.90 directly from https://npcap.com, verifies its SHA-256 and starts the publisher's wizard. Complete that wizard to continue. If prompted, restart Windows and rerun Setup. For offline or silent deployment, install Npcap first. Updating the pinned download requires updating its SHA-256 in Installer/HotspotManager.iss.

## Routing and visit status

The shared header shows Routing off, Starting, or Routing active. Click it to open Routing. It tracks Windows sharing, not connectivity to the Internet. Ethernet status is checked periodically.

Reports → Site requests includes DNS requests and filter-related hostnames visible in TLS and supported QUIC traffic. Blocked indicates a local DNS refusal. Filter applied indicates that Windows accepted a client-specific blocking filter. Rule match means a rule matched a name without a verified denial. Observed covers ordinary observations and legacy records. A request may be automatic. Neither a page view nor a packet drop can be inferred from a name alone. The same device and domain within 30 seconds retain the strongest evidence. Filter or export these statuses with the report.

## Website rules

Search domains matches any part of a saved domain, ignoring case. Clear restores all rows. Search never changes active policies.

Block adult sites enables the main switch and Local DNS. Packaged builds include HaGeZi’s NSFW domain list as separate GPLv3 data under Family, refreshed with builds when the pinned snapshot changes. Local matching covers visible TLS server names, correlated plain DNS replies from recognized resolvers, and supported QUIC names with nDPI. Matches can temporarily block a shared IP for the observed client and affect unrelated sites. Counts indicate requests, not confirmed drops. Packaged builds require Scripts/Prepare-Filters.ps1 for this data.

For additional protection, configure clients to use the displayed Local DNS address exclusively. Local DNS applies manual and family rules first, then sends remaining queries to Cloudflare Families (1.1.1.3 and 1.0.0.3). Test with https://nudity.testcategory.com/ and a normal page. Encrypted names, VPNs, alternate routes and cached sessions can limit coverage.

## Interface language

Choose **About → General & updates → Appearance** for Mint, Blue, Dark or RedWood. New profiles default to RedWood. The browser has an independent theme preference. Use Ctrl+1 through Ctrl+6 to switch Windows pages. The two global usage resets are under **Devices → Quota**.

Choose **About → Interface language → العربية** for Modern Standard Arabic or **حول التطبيق ← لغة الواجهة ← English** to switch back. The choice is saved per Windows user. Changing it keeps the current sharing session and quota selections. Device names, domain entries, addresses, diagnostic details from Windows, and existing records retain their original values. Hover over a switch in Website rules for an explanation.

## Exit and resume

The title bar shows the installed version. Only one RoutePilot instance runs per Windows desktop session. Launching the shortcut again activates the existing window, including when it is minimized or hidden. Closing with X keeps the tray app running by default. Disable background operation in About to exit instead. **Exit** in the window or the tray stops the managed hotspot or selected ICS pair and closes monitoring. If Windows reports a shutdown failure, the app stays open for retry. Exit saves the selected route, network name and password (protected for the current Windows user). With session restore enabled, an active Wi-Fi or wired session can resume on the saved adapters. Wired restore checks the saved gateway. If the pair or gateway differs, review Routing before starting manually. If ICS replaced your IP, stop sharing, enter the intended Gateway IPv4 and click Start sharing to confirm the change. Stop sharing before Exit to start idle. Windows DNS changes persist independently.

In Website rules, the **Enable website filters** switch pauses or resumes the enabled rules together. Individual switches keep their settings across restarts and output changes.

In About → Notifications, turn all optional pop-up notifications off or control quota warnings, device connections, available updates, and background reminders individually. The master switch preserves the individual choices, and all settings persist across restarts. Muting affects alerts only. Quota enforcement, device approval, reports, update checks, and important error dialogs continue to work.

## Startup and updates

Open **About → Startup & Background**. The default protected installation supports elevated startup. Other paths use Windows PowerShell to request UAC approval at logon. Re-enable startup after moving the executable. One Task Scheduler entry named RoutePilot.Logon launches for the interactive user after a short delay. UAC remains enabled. Turning off startup or uninstalling removes the task. When restoring an active session the app waits for the saved adapters and Windows profile, retrying at intervals of up to 15 seconds. Check the selected pair, gateway and device policies before using automatic restoration.

The updater uses the latest stable release of this repository. When GitHub limits API requests, the updater respects the cooldown and checks the public stable release page for the exact installer digest and size. If unavailable, retry at the displayed local time. The public fallback omits release notes. A partial download lives under Program Files in RoutePilot/Updates and is tied to the version and SHA-256 digest. Pause retains it across restarts. Check for updates and choose Resume. Cancel removes that partial file. A server without byte ranges restarts the download. A changed digest selects a separate download. A verified installer is rechecked before launch. The digest and manifest come from the same release and cannot replace Authenticode publisher verification.

## Reports and maintenance

Choose calendar presets or set both dates. Report dates use local time with an exclusive upper bound at the next midnight. Long chart ranges aggregate by day or month. Windows exports CSV or XLSX. The web query covers up to 367 calendar dates and compares usage with the preceding period. The desktop Blocked filter and the dedicated web Blocked attempts report select blocked rows before limiting results. Desktop and individual web reports show up to 10,000 requests, 10,000 events, 5,000 sessions and 5,000 alerts. Use narrower periods for busy networks. Filter, export all filtered pages to CSV or Excel (4 MiB request limit) or print the current page to PDF.

**About → System health** checks SQLite and displays current component and process status. Activity reflects what the app can observe. It cannot prove packets were blocked. History retention defaults to zero, meaning no automatic deletion. A positive interval deletes older history on application and startup. A date-range deletion takes a local database snapshot before removing matching report records across categories. Keep the local profile and backup files private.

**Back up profile** saves device quotas, device counters, limits, website rules, schedules and preferences to JSON. It excludes passwords, web credentials, the active listener address and automatic logon. Stop sharing before restoring a trusted file. Device records and full blocks merge, while schedules and preferences are replaced. The destination keeps its own credentials, retention and startup registration. Check adapters on a different PC. This file does not archive historical events.

## Device backups and browsing history

Devices → Export saves a plain JSON backup of device identities, permissions, bandwidth limits, quota cycles, usage and lifetime totals. Keep this file private. Stop sharing before importing a trusted backup. Matching MACs receive the saved policies and totals, other devices remain. Expired calendar cycles reset and session quotas restart with sharing. Passwords, site visits, global settings and historical reports are excluded.

Reports → Site requests clears the entire DNS history of a selected device or all devices after confirmation, regardless of date filters. New visits continue to be recorded.

## Network controls

New devices start with Internet OFF. WFP denies incoming unicast IPv4 and IPv6 frames on the sharing adapter by default. An approved MAC gets a higher-priority permit before Windows ICS translates addresses. Changing IP or missing address information in Windows no longer cancels approval. Broadcast DHCP requests, ARP and multicast neighbor discovery remain available. Website rules still apply at the forwarding layer. A randomized MAC that changes looks like a new device. MAC filtering cannot prevent impersonation. Verify access and blocking on a real Windows gateway with Npcap installed.

In Devices, select a client and enter independent download and upload limits in Mbps. Use 0 to remove a limit. Packet capture and temporary Windows Filtering Platform filters implement a best-effort policer. Bursts, retransmissions and adapter timing affect throughput. This does not queue traffic or guarantee a precise speed.

Website rules resolve the domain and its www counterpart. Use tiktok.com, facebook.com, instagram.com or linkedin.com for expanded app coverage. The app refreshes DNS every minute during monitoring and uses visible client DNS queries to resolve matching service subdomains with the PC's resolver. For supported apps the monitor also matches visible UDP DNS answers to recent client questions on configured or recognized resolvers, following aliases and excluding local addresses. Recently resolved IPs remain in memory for up to ten minutes to cover rotation. Updates replace both directions of the shared interface’s forwarding filters in one WFP transaction. Disabling a rule removes its contribution immediately. Shared addresses may affect other services, including Messenger. Encrypted DNS, VPNs, different client DNS answers and cached content can limit coverage. Test with fresh content on an approved device using only this gateway.

With a supported app rule enabled, the monitor also checks visible TLS server names in outbound TCP 443 ClientHello packets from approved devices with a known matching IP. Consecutive TCP segments from the same device and connection are reassembled in memory for up to three seconds (128 partial messages, 12 segments each). No TLS decryption or persistent storage of server names is involved in this check. An identified app destination is blocked on the sharing interface for that client IP for two minutes after the last match (64 pairs per device, 512 total). Other sites sharing that IP may be temporarily affected for that client. Website rules shows temporary app filters separately from DNS. A zero count does not rule out DNS blocks. QUIC, hidden names, missing or out-of-order segments and existing streams may escape detection.

### Optional filters in Website rules

- **nDPI app detection** runs the packaged nDPI 5.0 helper locally while supported rules are active. It receives visible TLS hostnames and bounded QUIC v1/v2 Initial datagrams on UDP 443 from approved devices with a matching client address. The client IP in the IP header is replaced before handoff. Samples pass through a private pipe and are not logged. A match must belong to an enabled profile to install a temporary filter. Built-in matching continues if the helper fails. For a local standalone build, run Scripts/Prepare-Filters.ps1 after publishing with MSYS2 UCRT64 and the packages listed in that script.
- Local DNS is off by default. Only use it if the status shows a listening address. It binds UDP and TCP port 53 exclusively on the sharing adapter and accepts known approved client IPs within their quota. Blocked names return NXDOMAIN. Other queries use the source adapter's first eligible IPv4 DNS server. Set the client DNS to the displayed LAN address without another resolver. Check the relay counters. If ICS already owns port 53 or the firewall prevents access, retain your previous DNS configuration. Do not disable SharedAccess. Pausing filters leaves the relay running. Restore client DNS before turning off Local DNS or stopping sharing.
- Reduce QUIC (DNS) suppresses HTTPS type 65 discovery, including HTTP/3 hints and other HTTPS record metadata. It does not drop UDP 443, block Alt-Svc, or force TCP. Limit encrypted DNS refuses known provider names and DDR discovery, not hardcoded addresses or direct connections. Both are opt-in and enable Local DNS. Neither changes system DNS or routing.
- Counters describe observed traffic, not verified drops. UDP 443 counts all applications. The native helper and the built-in matcher can both identify the same connection.

To test, disable mobile data and VPN, confirm that temporarily denying Internet in Devices stops a new search, then restore access. Force-stop the app, reopen it and search for new content. Check Website rules for temporary app filters and Reports for visible DNS queries. The capture is passive, so the first packets may already have passed before WFP applies the filter.

## Wi-Fi hotspot troubleshooting

Stop Ethernet sharing before starting Wi-Fi. A matching pre-existing ICS pair can be managed and stopped from the Ethernet panel. Wi-Fi output only meters a Wi-Fi Direct or hosted virtual adapter, even when Ethernet retains 192.168.137.1. Windows assigns the hotspot gateway. RoutePilot waits for the protected adapter’s IPv4 and Npcap binding.

If a phone sees the SSID but cannot join, forget the saved network and try Compatibility mode (2.4 GHz on supported systems). Leave the phone’s IP setting on DHCP. The latest observed DHCP message is for the entire virtual adapter. Discover/Request alone suggests a missing reply. ACK indicates a lease acknowledgement was observed, not that Internet access is approved. Check the phone’s current Wi-Fi MAC, approval and quota in Devices.

For a one-time remote repair, use the PC's **Web dashboard → Connection and certificate** permission while the dashboard is running. Select Wi-Fi and stop sharing and monitoring first. In the dashboard, open **Network tools on the PC**, enter the administrator password and confirm **Repair Wi-Fi DHCP**. Without permission, the dashboard only opens the desktop control. A route change, dashboard restart, password change or repair attempt revokes permission. If the dashboard disconnects, verify SharedAccess locally before retrying.

If the phone stalls at Obtaining IP, stop the hotspot and any existing Windows sharing first. **Repair hotspot DHCP** checks for active ICS shares and requests confirmation before cycling the Windows SharedAccess service. This may briefly interrupt virtual networking. It does not reset physical interfaces, start a second DHCP server or clear usage. Start Wi-Fi again and reconnect.

## Ethernet Sharing (ICS)

Enter the desired client gateway next to the target. Apply selection and Start sharing save it per adapter. Leave it blank to use automatic Windows ICS addressing. Starting ICS may briefly set 192.168.137.1. After Windows activates the selected pair, the app applies your address, disables DHCP on the target adapter and removes its IPv4 default gateway. This setting persists. The app verifies the address and requests shutdown on a mismatch.

While Windows changes interfaces, RoutePilot retries transient address conflicts. It accepts the requested static IP alongside the Windows 192.168.137.1/24 alias when DHCP is off and there is no default gateway on the output. It reports unexpected static aliases and multiple gateways without overwriting them.

If Windows already shares the exact source and target, confirm to manage that pair. An already correct fixed address is verified without restarting ICS or rewriting the IP. Stop, Exit and monitoring failures request shutdown of the managed pair. Unrelated shares are left alone.

Windows ICS may still offer DHCP leases on its own subnet. Avoid competing DHCP servers. For a custom address, manually configure each client's IP, mask, gateway and DNS. Approve the device in Devices and test Internet access. Ethernet resumes only with the matching saved adapters and gateway.

## Ethernet startup

Connect the Ethernet cable before starting ICS. Setup of the private interface may temporarily interrupt Npcap. The app keeps the selected adapter protected and retries a missing interface for up to ten seconds. If error 2150891563 persists, run `Scripts\Diagnose-Npcap.cmd`. Verify that the Ethernet adapter is Up and its Npcap driver binding is enabled in Windows Network Connections (`ncpa.cpl`).

## Verification

Run dotnet run --project Tests/TrafficChecks.csproj -c Release for counter, rate and domain checks. The disposable Windows CI runner also registers and removes temporary test filters on an unused interface with documentation addresses, verifies all four themes, responsive tables and rounded dropdowns at two sizes and builds the installer. CI also exercises the published executable with a separate working directory and tests nDPI with a loopback QUIC handshake when MsQuic is available. These checks do not measure real client throughput or prove that a specific phone’s traffic follows the sharing route.

## Website policy tabs

Enabled full blocks apply continuously while filtering is active. Scheduled rules add blocks during the selected days and local hours, including overnight windows. All-device schedules use the same domain, app-profile, DNS and destination filters as full blocks. Device-specific schedules affect only their selected clients. Upgrading converts legacy full-list windows into individual schedules for the then-enabled domains. Disable a full rule to use only the schedule for that site.

Device blocks → choose a device → Edit opens its rules. The group switch pauses that device’s private block list and preserves its individual switches. Devices has separate Overview, Quota and Bandwidth pages, all sharing the selected client.

The quota percentage uses the current quota cycle. Green is below 50%, orange starts at 50% and red at 80%. Existing site speed rules are ignored.

The monitor uses public DNS results, observed DNS, visible TLS names and supported nDPI names. Devices need a known, unambiguous current IP mapped to their MAC. Address changes, cached responses, encryption, private relays and VPNs may delay or defeat matching. Shared hosting can affect other sites. Verify with two approved devices and an unrelated site. Local DNS refusals require using RoutePilot as the resolver.

## Optional LAN dashboard

In About, choose a private IPv4 address on a trusted LAN, a port (8443 by default) and a unique password of 8–128 characters. The former default password is disabled. If you used it, choose a new password locally and enable the dashboard again. Existing custom passwords are preserved. Stopping the dashboard preserves your saved credential. Leave the password blank when updating an existing configuration to keep it. Enable the dashboard and compare the SHA-256 certificate fingerprint shown on the PC with the certificate presented in the browser before entering credentials. RoutePilot prefers a valid, locally trusted server certificate in Current User → Personal with its private key, Server Authentication EKU and the selected IP address in the SAN. Offline chain validation must succeed. Each client must trust the issuer. Otherwise the dashboard uses a self-signed certificate and browsers may warn. Export public certificate saves a .cer without the private key. Do not sign in if the fingerprint differs. Use the displayed HTTPS URL and username admin. Select Change password in the web header, enter the current password and confirm the new one. All sessions end. The Sites page separates global, scheduled and device rules. Stop web disables automatic startup. Exit stops the server. No port forwarding or public address is needed. Wait for the local HTTPS check and use **Copy HTTPS link**. If the PC connects but the phone cannot, check that both addresses belong to the displayed subnet. On a trusted network only, **Allow LAN in firewall** creates a temporary Windows rule for this executable, local IPv4, TCP port and client subnet on all profiles including Public. Stop web or Exit removes it. Existing explicit deny rules and wireless client isolation can still block access. When sharing, approve the phone in Devices first.

The dashboard only accepts requests from the chosen IPv4 subnet and uses configurable sessions. It starts independently of sharing and waits if the saved address is missing. Anyone with the admin password has administrator control of the dashboard, including reports and device access. Prefer a stable management address. Starting or stopping the selected route can interrupt access, especially if ICS reconfigures the listening adapter. Select adapters on the PC first. Windows failures can still require attention on the desktop. Overview refreshes every 15 seconds while visible. Use Refresh for the full snapshot. Select English, Arabic or Follow desktop language at login or in Settings. The browser saves those choices locally. Changing the password invalidates all sessions. Review and revoke other sessions in Settings.
