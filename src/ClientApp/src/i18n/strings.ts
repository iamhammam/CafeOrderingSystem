import type { OrderStatus, PaymentMethod, PaymentStatus, ServiceRequestType, UserRole } from '../lib/types';
import type { TableStatus } from '../lib/staffTypes';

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
    endedHint: 'Your previous session has ended. The QR code on your table now opens a fresh session.',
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
    qrHint: 'Each code is tied to its table. The URL includes the current join PIN; after staff resets the table the PIN rotates so the old QR URL stops working.',
    managersOnly: 'This page is for managers only.',
    zone: 'Zone'
  },
  home: {
    title: 'Welcome',
    body: 'Scan the QR code on your table to see the menu and order.',
    staffLogin: 'Staff sign-in'
  },
  ops: {
    nav: { kitchen: 'Kitchen', floor: 'Floor', dashboard: 'Dashboard', menu: 'Menu', tables: 'Tables', users: 'Staff', audit: 'Audit log', qr: 'QR codes' },
    labels: {
      roles: { Manager: 'Manager', Staff: 'Waiter / cashier', Barista: 'Barista' } as Record<UserRole, string>,
      methods: { Cash: 'Cash', Visa: 'Visa', CliQ: 'CliQ' } as Record<PaymentMethod, string>,
      payStatus: { Unpaid: 'Unpaid', PendingVerification: 'Awaiting verification', Paid: 'Paid', Failed: 'Failed' } as Record<PaymentStatus, string>,
      tableStatus: { Available: 'Free', Occupied: 'Occupied', Billing: 'Billing', Closed: 'Paid - reset needed' } as Record<TableStatus, string>,
      serviceTypes: { CallStaff: 'Call staff', Water: 'Water', Napkins: 'Napkins', Other: 'Other' } as Record<ServiceRequestType, string>
    },
    common: {
      save: 'Save', cancel: 'Cancel', apply: 'Apply', add: 'Add', search: 'Search', empty: 'Nothing here.', reason: 'Reason',
      all: 'All', previous: 'Previous', next: 'Next', page: (page: number, pages: number) => `Page ${page} of ${pages}`,
      done: 'Done', failed: 'Could not complete the action.', from: 'From', to: 'To', name: 'Name'
    },
    connection: { connected: 'Live', connecting: 'Connecting…', reconnecting: 'Reconnecting…', offline: 'Offline' },
    alerts: {
      title: 'Alerts', none: 'No alerts.', clear: 'Clear',
      newOrder: (table: number) => `New order - table ${table}`,
      orderReady: (table: number) => `Order ready - table ${table}`,
      service: (table: number, type: string) => `Table ${table}: ${type}`,
      bill: (table: number, total: string) => `Table ${table} asked for the bill (${total})`,
      cash: (table: number, amount: string) => `Table ${table} pays cash - collect ${amount}`,
      cliq: (table: number, amount: string) => `Table ${table} sent a CliQ transfer (${amount}) - verify it`,
      paidVisa: (table: number) => `Table ${table} paid via Visa - ready to reset`,
      paid: (table: number, method: string) => `Table ${table} payment confirmed (${method}) - ready to reset`,
      failed: (table: number) => `Table ${table}: payment failed`
    },
    kitchen: {
      title: 'Kitchen', pending: 'New', preparing: 'Preparing', ready: 'Ready', start: 'Start', markReady: 'Mark ready', serve: 'Serve',
      waitingServe: 'Waiting for a waiter', empty: 'No open orders.', outOfStock: 'Out of stock', stockTitle: 'Item availability',
      available: 'Available', soldOut: 'Sold out', table: (n: number) => `Table ${n}`
    },
    floor: {
      title: 'Floor', readyToServe: 'Ready to serve', requests: 'Guest requests', tables: 'Tables', myTables: 'My tables only',
      noReady: 'Nothing waiting.', noRequests: 'No open requests.', acknowledge: 'On my way', resolve: 'Done', mine: 'Mine',
      pin: 'Join PIN', orders: 'Orders', invoice: 'Invoice', noSession: 'This table is free.', serve: 'Serve',
      cancelOrder: 'Cancel order', cancelItem: 'Cancel item', confirmCash: 'Cash received', confirmCliq: 'Transfer verified',
      cliqReference: 'Transfer reference (optional)', rejectCliq: 'Transfer not received', cancelCard: 'Cancel card attempt',
      completeReset: 'Complete & reset table', abandon: 'Close empty session', ready: (n: number) => `${n} ready`,
      requestCount: (n: number) => `${n} request(s)`, total: 'Total', method: 'Method', status: 'Status',
      confirmReset: 'Reset this table for the next guest?', confirmCancelOrder: 'Why is this order cancelled?', close: 'Close'
    },
    dashboard: {
      title: 'Dashboard', revenue: 'Revenue', paidInvoices: 'Paid invoices', averageTicket: 'Average ticket', byMethod: 'Revenue by payment method',
      daily: 'Revenue per day', byStatus: 'Invoices by status', topItems: 'Top-selling items', timing: 'Speed of service',
      avgPrep: 'Average preparation', avgDelay: 'Average wait before serving', avgTotal: 'Average order to table', delayed: 'Service delays',
      staff: 'Staff accountability', orders: 'Orders', staffFilter: 'Staff member', method: 'Payment method', paymentStatus: 'Invoice status',
      orderStatus: 'Order status', quantity: 'Qty', ordersPrepared: 'Prepared', ordersServed: 'Served', confirmed: 'Payments confirmed',
      tablesHandled: 'Tables handled', tablesAssigned: 'Assigned tables', today: 'Today', last7: 'Last 7 days', note: (minutes: number) =>
        `A service delay is an order served, or still waiting, more than ${minutes} min after it was ready.`
    },
    audit: {
      title: 'Audit log', time: 'Time', actor: 'Who', action: 'Action', target: 'Target', details: 'Details', actionFilter: 'Action',
      actorFilter: 'Person', entityFilter: 'Entity', system: 'System', gateway: 'Payment gateway', showDetails: 'Details', total: (n: number) => `${n} entries`
    },
    menu: {
      title: 'Menu management', newItem: 'New item', category: 'Category', price: 'Price (JOD)', prep: 'Prep (min)', available: 'Available',
      saved: 'Saved', photo: 'Photo', uploadPhoto: 'Upload photo', changeName: 'Change name', name: 'Name', discount: 'Discount (%)', discountApplied: 'Discount applied'
    },
    tables: {
      title: 'Tables', zone: 'Zone', number: 'Number (optional)', assigned: 'Assigned staff', none: 'Nobody', newTable: 'New table', qr: 'Open QR sheet',
      actions: 'Actions', disabled: 'Disabled', disable: 'Disable', enable: 'Enable', delete: 'Delete',
      forceStop: 'Force stop session',
      confirmDelete: (n: number) => `Delete table #${n}? This cannot be undone.`,
      confirmForceStop: (n: number) => `Force stop session for table #${n}? This will end the session immediately without payment checks.`,
      deleted: 'Table deleted'
    },
    users: {
      title: 'Staff & logins', newUser: 'New login', username: 'Username', password: 'Password (10+ characters)', role: 'Role', active: 'Active',
      resetPassword: 'Reset password', newPassword: 'New password', you: '(you)', inactive: 'Inactive'
    }
  },
  errors: {
    table_not_available: 'This table is already in use.',
    table_disabled: 'This table is currently disabled.',
    table_has_sessions: 'Cannot delete table with active or past sessions. Disable it instead.',
    table_has_orders: 'Cannot delete table with order history. Disable it instead.',
    table_not_found: 'Table was not found.',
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
    endedHint: 'انتهت جلستك السابقة. رمز QR على طاولتك يفتح الآن جلسة جديدة.',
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
    qrHint: 'كل رمز مرتبط بطاولته. الرابط يتضمن رمز الدخول الحالي؛ بعد إعادة تعيين الطاولة من قبل الموظفين يتغير الرمز فيبطل رابط QR القديم.',
    managersOnly: 'هذه الصفحة للمدراء فقط.',
    zone: 'المنطقة'
  },
  home: {
    title: 'أهلاً بك',
    body: 'امسح رمز QR الموجود على طاولتك لعرض القائمة والطلب.',
    staffLogin: 'تسجيل دخول الموظفين'
  },
  ops: {
    nav: { kitchen: 'المطبخ', floor: 'الصالة', dashboard: 'لوحة التحكم', menu: 'القائمة', tables: 'الطاولات', users: 'الموظفون', audit: 'سجل التدقيق', qr: 'رموز QR' },
    labels: {
      roles: { Manager: 'مدير', Staff: 'نادل / كاشير', Barista: 'باريستا' },
      methods: { Cash: 'نقداً', Visa: 'Visa', CliQ: 'CliQ' },
      payStatus: { Unpaid: 'غير مدفوعة', PendingVerification: 'بانتظار التحقق', Paid: 'مدفوعة', Failed: 'فشلت' },
      tableStatus: { Available: 'فارغة', Occupied: 'مشغولة', Billing: 'فاتورة', Closed: 'مدفوعة - بانتظار التجهيز' },
      serviceTypes: { CallStaff: 'نداء الموظف', Water: 'ماء', Napkins: 'مناديل', Other: 'أخرى' }
    },
    common: {
      save: 'حفظ', cancel: 'إلغاء', apply: 'تطبيق', add: 'إضافة', search: 'بحث', empty: 'لا يوجد شيء هنا.', reason: 'السبب',
      all: 'الكل', previous: 'السابق', next: 'التالي', page: (page: number, pages: number) => `الصفحة ${page} من ${pages}`,
      done: 'تم', failed: 'تعذّر تنفيذ الإجراء.', from: 'من', to: 'إلى', name: 'الاسم'
    },
    connection: { connected: 'مباشر', connecting: 'جارٍ الاتصال…', reconnecting: 'جارٍ إعادة الاتصال…', offline: 'غير متصل' },
    alerts: {
      title: 'التنبيهات', none: 'لا توجد تنبيهات.', clear: 'مسح',
      newOrder: (table: number) => `طلب جديد - طاولة ${table}`,
      orderReady: (table: number) => `الطلب جاهز - طاولة ${table}`,
      service: (table: number, type: string) => `طاولة ${table}: ${type}`,
      bill: (table: number, total: string) => `طاولة ${table} طلبت الفاتورة (${total})`,
      cash: (table: number, amount: string) => `طاولة ${table} تدفع نقداً - استلم ${amount}`,
      cliq: (table: number, amount: string) => `طاولة ${table} أرسلت تحويل CliQ (${amount}) - تحقق منه`,
      paidVisa: (table: number) => `طاولة ${table} دفعت بـ Visa - جاهزة للتجهيز`,
      paid: (table: number, method: string) => `تم تأكيد دفع طاولة ${table} (${method}) - جاهزة للتجهيز`,
      failed: (table: number) => `طاولة ${table}: فشل الدفع`
    },
    kitchen: {
      title: 'المطبخ', pending: 'جديد', preparing: 'قيد التحضير', ready: 'جاهز', start: 'ابدأ', markReady: 'جاهز', serve: 'قدّم',
      waitingServe: 'بانتظار النادل', empty: 'لا توجد طلبات مفتوحة.', outOfStock: 'نفد من المخزون', stockTitle: 'توفر الأصناف',
      available: 'متوفر', soldOut: 'نفد', table: (n: number) => `طاولة ${n}`
    },
    floor: {
      title: 'الصالة', readyToServe: 'جاهز للتقديم', requests: 'طلبات الضيوف', tables: 'الطاولات', myTables: 'طاولاتي فقط',
      noReady: 'لا شيء بالانتظار.', noRequests: 'لا توجد طلبات مفتوحة.', acknowledge: 'في الطريق', resolve: 'تم', mine: 'لي',
      pin: 'رمز الانضمام', orders: 'الطلبات', invoice: 'الفاتورة', noSession: 'هذه الطاولة فارغة.', serve: 'قدّم',
      cancelOrder: 'إلغاء الطلب', cancelItem: 'إلغاء الصنف', confirmCash: 'تم استلام النقد', confirmCliq: 'تم التحقق من التحويل',
      cliqReference: 'مرجع التحويل (اختياري)', rejectCliq: 'لم يصل التحويل', cancelCard: 'إلغاء محاولة البطاقة',
      completeReset: 'إنهاء وتجهيز الطاولة', abandon: 'إغلاق جلسة فارغة', ready: (n: number) => `${n} جاهز`,
      requestCount: (n: number) => `${n} طلب`, total: 'الإجمالي', method: 'الطريقة', status: 'الحالة',
      confirmReset: 'تجهيز هذه الطاولة للضيف التالي؟', confirmCancelOrder: 'ما سبب إلغاء هذا الطلب؟', close: 'إغلاق'
    },
    dashboard: {
      title: 'لوحة التحكم', revenue: 'الإيرادات', paidInvoices: 'الفواتير المدفوعة', averageTicket: 'متوسط الفاتورة', byMethod: 'الإيرادات حسب طريقة الدفع',
      daily: 'الإيرادات اليومية', byStatus: 'الفواتير حسب الحالة', topItems: 'الأصناف الأكثر مبيعاً', timing: 'سرعة الخدمة',
      avgPrep: 'متوسط التحضير', avgDelay: 'متوسط الانتظار قبل التقديم', avgTotal: 'متوسط الوقت من الطلب إلى الطاولة', delayed: 'تأخيرات الخدمة',
      staff: 'مساءلة الموظفين', orders: 'الطلبات', staffFilter: 'الموظف', method: 'طريقة الدفع', paymentStatus: 'حالة الفاتورة',
      orderStatus: 'حالة الطلب', quantity: 'الكمية', ordersPrepared: 'حضّر', ordersServed: 'قدّم', confirmed: 'دفعات مؤكدة',
      tablesHandled: 'طاولات تعامل معها', tablesAssigned: 'طاولات مسندة', today: 'اليوم', last7: 'آخر 7 أيام', note: (minutes: number) =>
        `تأخير الخدمة هو طلب قُدّم، أو ما زال ينتظر، بعد أكثر من ${minutes} دقيقة من جاهزيته.`
    },
    audit: {
      title: 'سجل التدقيق', time: 'الوقت', actor: 'من', action: 'الإجراء', target: 'الهدف', details: 'التفاصيل', actionFilter: 'الإجراء',
      actorFilter: 'الشخص', entityFilter: 'الكيان', system: 'النظام', gateway: 'بوابة الدفع', showDetails: 'التفاصيل', total: (n: number) => `${n} سجل`
    },
    menu: {
      title: 'إدارة القائمة', newItem: 'صنف جديد', category: 'الفئة', price: 'السعر (دينار)', prep: 'التحضير (دقيقة)', available: 'متوفر',
      saved: 'تم الحفظ', photo: 'الصورة', uploadPhoto: 'رفع صورة', changeName: 'تغيير الاسم', name: 'الاسم', discount: 'الخصم (%)', discountApplied: 'تم تطبيق الخصم'
    },
    tables: {
      title: 'الطاولات', zone: 'المنطقة', number: 'الرقم (اختياري)', assigned: 'الموظف المسؤول', none: 'لا أحد', newTable: 'طاولة جديدة', qr: 'فتح صفحة QR',
      actions: 'الإجراءات', disabled: 'معطلة', disable: 'تعطيل', enable: 'تفعيل', delete: 'حذف',
      forceStop: 'إيقاف الجلسة إجبارياً',
      confirmDelete: (n: number) => `هل تريد حذف الطاولة رقم ${n}؟ لا يمكن التراجع عن هذا الإجراء.`,
      confirmForceStop: (n: number) => `هل تريد إيقاف الجلسة للطاولة رقم ${n} إجبارياً؟ سيؤدي هذا لإنهاء الجلسة فوراً دون التحقق من الدفع.`,
      deleted: 'تم حذف الطاولة'
    },
    users: {
      title: 'الموظفون وحسابات الدخول', newUser: 'حساب جديد', username: 'اسم المستخدم', password: 'كلمة المرور (10 أحرف فأكثر)', role: 'الدور', active: 'فعّال',
      resetPassword: 'إعادة تعيين كلمة المرور', newPassword: 'كلمة المرور الجديدة', you: '(أنت)', inactive: 'غير فعّال'
    }
  },
  errors: {
    table_not_available: 'هذه الطاولة قيد الاستخدام.',
    table_disabled: 'هذه الطاولة معطلة حالياً.',
    table_has_sessions: 'لا يمكن حذف طاولة لها جلسات نشطة أو سابقة. يرجى تعطيلها بدلاً من ذلك.',
    table_has_orders: 'لا يمكن حذف طاولة لها طلبات سابقة. يرجى تعطيلها بدلاً من ذلك.',
    table_not_found: 'تعذر العثور على الطاولة.',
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
