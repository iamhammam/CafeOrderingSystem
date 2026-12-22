import type { OrderStatus, ServiceRequestType } from '../lib/types';

type OpenServiceType = Exclude<ServiceRequestType, 'Other'>;

export const en = {
  appName: 'Café',
  loading: 'Loading…',
  retry: 'Try again',
  close: 'Close',
  switchLanguage: 'العربية',
  table: (n: number) => `Table ${n}`,
  sharePin: 'Friends can join this table with PIN',
  tabs: { menu: 'Menu', orders: 'My orders', bill: 'Bill' },
  states: {
    invalidTitle: 'QR code not recognised',
    invalidBody: 'Please scan the code on your table again, or ask a member of staff.',
    occupiedTitle: 'This table is already in use',
    occupiedBody:
      'If you are sitting with friends, enter the 6-digit PIN shown at the top of their screen. Otherwise please ask a member of staff.',
    pinLabel: 'Table PIN',
    join: 'Join table',
    endedTitle: 'Thank you for visiting!',
    endedBody: 'Your table has been closed. Scan the QR code again to start a new order.',
    scanAgain: 'Start again',
    errorTitle: 'Something went wrong',
    errorBody: 'Please check your connection and try again.'
  },
  menu: {
    add: 'Add',
    unavailable: 'Unavailable',
    minutes: (m: number) => `${m} min`,
    viewOrder: (count: number) => `View order (${count})`,
    cartTitle: 'Your order',
    cartEmpty: 'Your order is empty.',
    notesPlaceholder: 'Notes (e.g. no sugar)',
    remove: 'Remove',
    estimate: 'Estimated total',
    estimateNote: 'The final price is calculated by the café, including service and tax.',
    send: 'Send order',
    sending: 'Sending…',
    sent: 'Order sent to the kitchen!',
    paused: 'Ordering is paused while the bill is open. Open the Bill tab to add more items.',
    loadFailed: 'The menu could not be loaded.'
  },
  orders: {
    empty: 'You have not ordered anything yet.',
    orderNumber: (n: number) => `Order #${n}`,
    cancelledItem: 'cancelled',
    status: {
      Pending: 'Received',
      Preparing: 'Being prepared',
      Ready: 'Ready — on its way to you',
      Served: 'Served',
      Cancelled: 'Cancelled'
    } as Record<OrderStatus, string>
  },
  service: {
    title: 'Need help?',
    types: { CallStaff: 'Call staff', Water: 'Water', Napkins: 'Napkins' } as Record<OpenServiceType, string>,
    requested: 'Staff notified',
    onTheWay: 'On the way'
  },
  bill: {
    request: 'Request the bill',
    nothingYet: 'Order something first to see your bill.',
    subtotal: 'Subtotal',
    service: 'Service',
    tax: 'Tax',
    total: 'Total',
    addMore: 'Add more items',
    choose: 'How would you like to pay?',
    cash: 'Cash',
    cliq: 'CliQ transfer',
    visa: 'Card (Visa)',
    cashNotice: 'A member of staff is on the way to collect the cash.',
    cliqTitle: 'Transfer with CliQ',
    alias: 'Alias',
    iban: 'IBAN',
    accountName: 'Account name',
    amount: 'Exact amount',
    reference: 'Reference (add it to the transfer note)',
    copy: 'Copy',
    copied: 'Copied',
    cliqWaiting: 'Waiting for the café to confirm your transfer…',
    payByCard: 'Pay by card',
    cardNotice: 'Complete the payment on the secure page, then come back here.',
    devSimulate: 'DEV: simulate a successful card payment',
    paidTitle: 'Paid — thank you!',
    paidBody: 'A member of staff will clear the table. Have a lovely day.',
    failed: 'The payment was not completed. Please choose how to pay again.',
    failedReason: (reason: string) => `Reason: ${reason}`
  },
  staff: {
    loginTitle: 'Staff sign-in',
    username: 'Username',
    password: 'Password',
    signIn: 'Sign in',
    signingIn: 'Signing in…',
    signOut: 'Sign out',
    qrTitle: 'Table QR codes',
    print: 'Print all',
    download: 'Download PNG',
    scanToOrder: 'Scan to order',
    qrHint: 'Each code is permanent for its table. A new private session is created whenever a guest scans it.',
    managersOnly: 'This page is for managers only.',
    zone: 'Zone'
  },
  home: {
    title: 'Welcome',
    body: 'Scan the QR code on your table to see the menu and order.',
    staffLogin: 'Staff sign-in'
  },
  errors: {
    table_not_available: 'This table is already in use.',
    no_billable_orders: 'There is nothing to pay yet.',
    session_not_active: 'Ordering is paused while the bill is open.',
    session_not_in_billing: 'Please request the bill first.',
    menu_item_unavailable: 'One of the items is no longer available.',
    validation_failed: 'Please check what you entered and try again.',
    duplicate_service_request: 'Staff has already been notified.',
    payment_in_progress: 'A payment is already in progress. Please finish it or ask a member of staff.',
    payment_not_changeable: 'The payment method can no longer be changed.',
    forbidden: 'That PIN is not correct.',
    not_found: 'We could not find that. Please scan the QR code again.',
    rate_limited: 'Too many attempts. Please wait a moment and try again.',
    invalid_credentials: 'Invalid username or password.',
    account_locked: 'Too many failed attempts. Please try again later.',
    unauthorized: 'Please sign in.',
    network: 'No connection. Please check your internet and try again.',
    unknown: 'Something went wrong. Please try again.'
  } as Record<string, string>
};

export type Strings = typeof en;

export const ar: Strings = {
  appName: 'المقهى',
  loading: 'جارٍ التحميل…',
  retry: 'حاول مرة أخرى',
  close: 'إغلاق',
  switchLanguage: 'English',
  table: (n: number) => `طاولة ${n}`,
  sharePin: 'يمكن لأصدقائك الانضمام إلى هذه الطاولة بالرمز',
  tabs: { menu: 'القائمة', orders: 'طلباتي', bill: 'الفاتورة' },
  states: {
    invalidTitle: 'رمز QR غير معروف',
    invalidBody: 'يرجى مسح الرمز الموجود على طاولتك مرة أخرى أو اسأل أحد الموظفين.',
    occupiedTitle: 'هذه الطاولة قيد الاستخدام',
    occupiedBody:
      'إذا كنت جالساً مع أصدقاء، أدخل الرمز المكوّن من 6 أرقام الظاهر أعلى شاشتهم. وإلا فيرجى سؤال أحد الموظفين.',
    pinLabel: 'رمز الطاولة',
    join: 'الانضمام إلى الطاولة',
    endedTitle: 'شكراً لزيارتكم!',
    endedBody: 'تم إغلاق طاولتك. امسح رمز QR مرة أخرى لبدء طلب جديد.',
    scanAgain: 'ابدأ من جديد',
    errorTitle: 'حدث خطأ ما',
    errorBody: 'يرجى التحقق من الاتصال والمحاولة مرة أخرى.'
  },
  menu: {
    add: 'أضف',
    unavailable: 'غير متوفر',
    minutes: (m: number) => `${m} دقيقة`,
    viewOrder: (count: number) => `عرض الطلب (${count})`,
    cartTitle: 'طلبك',
    cartEmpty: 'طلبك فارغ.',
    notesPlaceholder: 'ملاحظات (مثال: بدون سكر)',
    remove: 'إزالة',
    estimate: 'المجموع التقديري',
    estimateNote: 'السعر النهائي يحسبه المقهى شاملاً الخدمة والضريبة.',
    send: 'إرسال الطلب',
    sending: 'جارٍ الإرسال…',
    sent: 'تم إرسال الطلب إلى المطبخ!',
    paused: 'الطلب متوقف أثناء فتح الفاتورة. افتح تبويب الفاتورة لإضافة المزيد.',
    loadFailed: 'تعذّر تحميل القائمة.'
  },
  orders: {
    empty: 'لم تطلب شيئاً بعد.',
    orderNumber: (n: number) => `الطلب رقم ${n}`,
    cancelledItem: 'ملغي',
    status: {
      Pending: 'تم الاستلام',
      Preparing: 'قيد التحضير',
      Ready: 'جاهز — في طريقه إليك',
      Served: 'تم التقديم',
      Cancelled: 'ملغي'
    }
  },
  service: {
    title: 'تحتاج مساعدة؟',
    types: { CallStaff: 'نداء الموظف', Water: 'ماء', Napkins: 'مناديل' },
    requested: 'تم إبلاغ الموظف',
    onTheWay: 'في الطريق'
  },
  bill: {
    request: 'اطلب الفاتورة',
    nothingYet: 'اطلب شيئاً أولاً لتظهر الفاتورة.',
    subtotal: 'المجموع الفرعي',
    service: 'الخدمة',
    tax: 'الضريبة',
    total: 'الإجمالي',
    addMore: 'أضف المزيد',
    choose: 'كيف تود الدفع؟',
    cash: 'نقداً',
    cliq: 'تحويل CliQ',
    visa: 'بطاقة (Visa)',
    cashNotice: 'أحد الموظفين في طريقه إليك لاستلام المبلغ نقداً.',
    cliqTitle: 'حوّل عبر CliQ',
    alias: 'الاسم المستعار',
    iban: 'IBAN',
    accountName: 'اسم الحساب',
    amount: 'المبلغ بالضبط',
    reference: 'المرجع (أضفه إلى ملاحظة التحويل)',
    copy: 'نسخ',
    copied: 'تم النسخ',
    cliqWaiting: 'بانتظار تأكيد المقهى لتحويلك…',
    payByCard: 'ادفع بالبطاقة',
    cardNotice: 'أكمل الدفع في الصفحة الآمنة ثم عد إلى هنا.',
    devSimulate: 'DEV: محاكاة دفع ناجح بالبطاقة',
    paidTitle: 'تم الدفع — شكراً لك!',
    paidBody: 'سيقوم أحد الموظفين بتجهيز الطاولة. نتمنى لك يوماً سعيداً.',
    failed: 'لم تكتمل عملية الدفع. اختر طريقة الدفع من جديد.',
    failedReason: (reason: string) => `السبب: ${reason}`
  },
  staff: {
    loginTitle: 'تسجيل دخول الموظفين',
    username: 'اسم المستخدم',
    password: 'كلمة المرور',
    signIn: 'دخول',
    signingIn: 'جارٍ الدخول…',
    signOut: 'تسجيل الخروج',
    qrTitle: 'رموز QR للطاولات',
    print: 'طباعة الكل',
    download: 'تنزيل PNG',
    scanToOrder: 'امسح للطلب',
    qrHint: 'كل رمز ثابت لطاولته. تُنشأ جلسة خاصة جديدة كلما مسحه ضيف.',
    managersOnly: 'هذه الصفحة للمدراء فقط.',
    zone: 'المنطقة'
  },
  home: {
    title: 'أهلاً بك',
    body: 'امسح رمز QR الموجود على طاولتك لعرض القائمة والطلب.',
    staffLogin: 'تسجيل دخول الموظفين'
  },
  errors: {
    table_not_available: 'هذه الطاولة قيد الاستخدام.',
    no_billable_orders: 'لا يوجد ما يُدفع بعد.',
    session_not_active: 'الطلب متوقف أثناء فتح الفاتورة.',
    session_not_in_billing: 'يرجى طلب الفاتورة أولاً.',
    menu_item_unavailable: 'أحد الأصناف لم يعد متوفراً.',
    validation_failed: 'يرجى مراجعة ما أدخلته والمحاولة مرة أخرى.',
    duplicate_service_request: 'تم إبلاغ الموظف مسبقاً.',
    payment_in_progress: 'هناك عملية دفع جارية. يرجى إكمالها أو سؤال أحد الموظفين.',
    payment_not_changeable: 'لم يعد بالإمكان تغيير طريقة الدفع.',
    forbidden: 'الرمز غير صحيح.',
    not_found: 'تعذّر العثور على ذلك. يرجى مسح رمز QR مرة أخرى.',
    rate_limited: 'محاولات كثيرة. يرجى الانتظار قليلاً ثم المحاولة مرة أخرى.',
    invalid_credentials: 'اسم المستخدم أو كلمة المرور غير صحيحة.',
    account_locked: 'محاولات فاشلة كثيرة. يرجى المحاولة لاحقاً.',
    unauthorized: 'يرجى تسجيل الدخول.',
    network: 'لا يوجد اتصال. يرجى التحقق من الإنترنت والمحاولة مرة أخرى.',
    unknown: 'حدث خطأ ما. يرجى المحاولة مرة أخرى.'
  }
};

/** Friendly text for an API error code, with a safe fallback. */
export function errorText(strings: Strings, code: string | null | undefined): string {
  if (!code) return strings.errors.unknown;
  return strings.errors[code] ?? strings.errors.unknown;
}
