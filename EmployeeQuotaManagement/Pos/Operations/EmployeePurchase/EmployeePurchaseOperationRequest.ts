import { ExtensionOperationRequestBase } from "PosApi/Create/Operations";
import EmployeePurchaseOperationResponse from "./EmployeePurchaseOperationResponse";

/**
 * Request for the Employee Purchase operation (ID: 60010).
 * Initiates the employee ID validation, quota check, and discount application flow.
 *
 * TRAINING NOTES FOR F&O DEVELOPERS:
 *   - Every POS custom operation requires three files:
 *       1. OperationRequest     — the data contract (this file)
 *       2. OperationResponse    — the return contract
 *       3. OperationRequestFactory   — creates the request from button grid context
 *       4. OperationRequestHandler   — executes the business logic
 *   - The operationId (60010) must match the "operationId" in manifest.json.
 *     Mismatch causes the operation to silently not execute.
 *   - correlationId is provided by the POS framework for log tracing.
 *     Always pass it through to child operations and dialog calls.
 */
export default class EmployeePurchaseOperationRequest<TResponse extends EmployeePurchaseOperationResponse>
    extends ExtensionOperationRequestBase<TResponse>
{
    constructor(correlationId: string) {
        super(60010, correlationId);
    }
}
