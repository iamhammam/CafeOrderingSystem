namespace CafeOrdering.Domain.Enums;

// Explicit numeric values: they are persisted, never renumber.

public enum TableStatus { Available = 0, Occupied = 1, Billing = 2, Closed = 3 }

public enum SessionStatus { Active = 0, PaymentRequested = 1, Paid = 2, Expired = 3 }

public enum SessionEndReason { Completed = 0, Abandoned = 1 }

public enum OrderStatus { Pending = 0, Preparing = 1, Ready = 2, Served = 3, Cancelled = 4 }

public enum PaymentMethod { Cash = 0, Visa = 1, CliQ = 2 }

public enum PaymentStatus { Unpaid = 0, PendingVerification = 1, Paid = 2, Failed = 3 }

public enum ServiceRequestType { CallStaff = 0, Water = 1, Napkins = 2, Other = 3 }

public enum ServiceRequestStatus { Pending = 0, Acknowledged = 1, Resolved = 2, Cancelled = 3 }

public enum UserRole { Manager = 0, Staff = 1, Barista = 2 }

public enum AuditActorType { User = 0, Customer = 1, System = 2, Gateway = 3 }

public enum GatewayApplyResult { Applied = 0, Duplicate = 1 }
