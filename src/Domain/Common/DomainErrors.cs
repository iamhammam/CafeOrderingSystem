namespace CafeOrdering.Domain.Common;

/// <summary>Stable machine-readable error codes. The API layer maps these to HTTP status codes / UI messages.</summary>
public static class DomainErrors
{
    public const string Validation = "validation_failed";
    public const string Forbidden = "forbidden";
    public const string InvalidStateTransition = "invalid_state_transition";

    public const string TableNotAvailable = "table_not_available";
    public const string QrPinMismatch = "qr_pin_mismatch";
    public const string NoCurrentSession = "no_current_session";
    public const string SessionNotActive = "session_not_active";
    public const string SessionNotInBilling = "session_not_in_billing";
    public const string SessionExpired = "session_expired";

    public const string MenuItemUnavailable = "menu_item_unavailable";
    public const string NoBillableOrders = "no_billable_orders";
    public const string UnfinishedOrders = "unfinished_orders";
    public const string UnpaidOrdersExist = "unpaid_orders_exist";

    public const string PaymentNotSettled = "payment_not_settled";
    public const string PaymentNotChangeable = "payment_not_changeable";
    public const string PaymentInProgress = "payment_in_progress";
    public const string PaymentMethodMismatch = "payment_method_mismatch";
    public const string PaymentAmountMismatch = "payment_amount_mismatch";
    public const string PaymentReferenceMismatch = "payment_reference_mismatch";

    public const string DuplicateServiceRequest = "duplicate_service_request";
    public const string Duplicate = "duplicate";

    public const string TableDisabled = "table_disabled";
    public const string TableHasSessions = "table_has_sessions";
    public const string TableHasOrders = "table_has_orders";
    public const string TableNotFound = "table_not_found";
}
