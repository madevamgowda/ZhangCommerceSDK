import { ExtensionOperationRequestFactoryFunctionType, IOperationContext } from "PosApi/Create/Operations";
import { ClientEntities } from "PosApi/Entities";
import EmployeePurchaseOperationRequest from "./EmployeePurchaseOperationRequest";
import EmployeePurchaseOperationResponse from "./EmployeePurchaseOperationResponse";

/**
 * Factory that creates an EmployeePurchaseOperationRequest when the button is pressed.
 *
 * TRAINING NOTES FOR F&O DEVELOPERS:
 *   - The factory is invoked by the POS button grid runtime before the handler runs.
 *   - actionParameters come from the button grid configuration in HQ
 *     (Retail and Commerce > Channel setup > POS > Button grids).
 *     You can pass store-specific parameters (e.g., discount override %) from there.
 *   - Return { canceled: true } here if you need to block the operation
 *     based on the current cart state BEFORE the handler runs.
 *     Example: block if cart is empty.
 */
const getOperationRequest: ExtensionOperationRequestFactoryFunctionType<EmployeePurchaseOperationResponse> =
    function (
        context: IOperationContext,
        operationId: number,
        actionParameters: string[],
        correlationId: string
    ): Promise<ClientEntities.ICancelableDataResult<EmployeePurchaseOperationRequest<EmployeePurchaseOperationResponse>>>
    {
        return Promise.resolve({
            canceled: false,
            data: new EmployeePurchaseOperationRequest<EmployeePurchaseOperationResponse>(correlationId)
        });
    };

export default getOperationRequest;
