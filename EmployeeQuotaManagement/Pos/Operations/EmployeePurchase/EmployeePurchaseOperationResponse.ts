import { Response } from "PosApi/Create/Operations";

/**
 * Response for the Employee Purchase operation.
 * No data payload needed — the operation's side effects (discount applied,
 * cart extension property set) are visible in the cart directly.
 */
export default class EmployeePurchaseOperationResponse implements Response { }
