import { ExtensionOperationRequestType, ExtensionOperationRequestHandlerBase } from "PosApi/Create/Operations";
import { ClientEntities, ProxyEntities } from "PosApi/Entities";
import { StringExtensions } from "PosApi/TypeExtensions";
import {
    GetCurrentCartClientRequest,
    GetCurrentCartClientResponse,
    SaveExtensionPropertiesOnCartClientRequest,
    SaveExtensionPropertiesOnCartClientResponse
} from "PosApi/Consume/Cart";
import {
    TotalDiscountPercentOperationRequest,
    TotalDiscountPercentOperationResponse
} from "PosApi/Consume/Cart";
import {
    ShowMessageDialogClientRequest,
    ShowMessageDialogClientResponse,
    IMessageDialogOptions
} from "PosApi/Consume/Dialogs";
import EmployeePurchaseOperationRequest from "./EmployeePurchaseOperationRequest";
import EmployeePurchaseOperationResponse from "./EmployeePurchaseOperationResponse";
import EmployeeIdInputDialog from "../../Dialogs/EmployeeIdInputDialog";
import QuotaExceededDialog from "../../Dialogs/QuotaExceededDialog";

/**
 * TRAINING NOTES FOR F&O DEVELOPERS:
 * This handler is the central orchestrator for the Employee Purchase flow.
 * It demonstrates four key POS SDK concepts in sequence:
 *
 *   1. DIALOG PATTERN: ExtensionTemplatedDialogBase with IAlphanumericNumPad
 *      for collecting free-text employee ID input.
 *
 *   2. CRT CALL PATTERN: Calling a generated DataService request (from
 *      EmployeeQuotaController) to reach the CRT GetEmployeeQuotaDataService.
 *      The generated files (DataServiceRequests.g.ts / DataServiceEntities.g.ts)
 *      are produced automatically by the Pos project build from the controller.
 *
 *   3. EXTENSION PROPERTY PATTERN: Tagging the cart with the employee ID using
 *      SaveExtensionPropertiesOnCartClientRequest. This extension property is
 *      carried through to the SalesOrder and read by the CRT checkout trigger.
 *
 *   4. DISCOUNT PATTERN: TotalDiscountPercentOperationRequest applies a
 *      percentage discount to the cart total. This is a manual POS-level discount,
 *      not a D365 pricing engine discount (no trade agreement involved).
 *      F&O developers: this is equivalent to a manual "header discount" in AX.
 *
 * IMPORTANT: The CRT-generated DataService import paths below use a placeholder.
 * After building the Pos project once, the actual generated paths will be:
 *   "DataService/DataServiceRequests.g"  and  "DataService/DataServiceEntities.g"
 * Replace the TODO imports when the build generates these files.
 */

const EMPLOYEE_ID_EXT_PROP_KEY = "GHZ_EMPLOYEE_PURCHASE_EMPLOYEEID";
const EMPLOYEE_DISCOUNT_PERCENT = 20;

export default class EmployeePurchaseOperationRequestHandler<TResponse extends EmployeePurchaseOperationResponse>
    extends ExtensionOperationRequestHandlerBase<TResponse>
{
    public supportedRequestType(): ExtensionOperationRequestType<TResponse> {
        return EmployeePurchaseOperationRequest;
    }

    public executeAsync(
        request: EmployeePurchaseOperationRequest<TResponse>
    ): Promise<ClientEntities.ICancelableDataResult<TResponse>> {

        const correlationId = request.correlationId;

        // STEP 1: Show Employee ID input dialog
        let inputDialog = new EmployeeIdInputDialog();

        return inputDialog.open().then(
            (inputResult): Promise<ClientEntities.ICancelableDataResult<TResponse>> => {

                if (inputResult.canceled || StringExtensions.isNullOrWhitespace(inputResult.employeeId)) {
                    return Promise.resolve({ canceled: true, data: null });
                }

                const employeeId = inputResult.employeeId.trim();
                const now = new Date();
                const year = now.getFullYear();
                const month = now.getMonth() + 1; // JavaScript months are 0-based

                // STEP 2: Call CRT to get quota (online via RTS, or offline via channel DB)
                // TODO: Replace with generated DataService call after first build:
                //   import { EmployeeQuota } from "DataService/DataServiceRequests.g";
                //   new EmployeeQuota.GetEmployeeQuotaInfoRequest(employeeId, year, month)
                //
                // For now, this uses the raw HTTP client as a placeholder to demonstrate the pattern.
                // Trainees: implement the generated DataService call here as Exercise 2.
                return this.getEmployeeQuota(employeeId, year, month).then(
                    (quotaResult): Promise<ClientEntities.ICancelableDataResult<TResponse>> => {

                        if (quotaResult.canceled) {
                            return Promise.resolve({ canceled: true, data: null });
                        }

                        const quotaInfo = quotaResult.data;

                        // Show offline cache warning if data came from channel DB
                        if (quotaInfo.IsOfflineCache) {
                            this.context.logger.logWarning(
                                "GHZ:EmployeePurchase",
                                "Quota loaded from offline channel DB cache — data may be up to 24h old.");
                        }

                        if (quotaInfo.RemainingAmount > 0) {
                            // STEP 3a: Quota available — apply discount
                            return this.applyEmployeeDiscountAsync(
                                employeeId, quotaInfo, correlationId);
                        } else {
                            // STEP 3b: Quota exhausted — manager override flow
                            return this.handleQuotaExceededAsync(
                                employeeId, quotaInfo, correlationId);
                        }
                    }
                );
            }
        ).then((result): ClientEntities.ICancelableDataResult<TResponse> => {
            return <ClientEntities.ICancelableDataResult<TResponse>>{
                canceled: result ? result.canceled : true,
                data: <TResponse>new EmployeePurchaseOperationResponse()
            };
        }).catch((reason: any): ClientEntities.ICancelableDataResult<TResponse> => {
            this.context.logger.logError(
                "GHZ:EmployeePurchaseOperationRequestHandler",
                "Unhandled error in employee purchase flow: " + JSON.stringify(reason));
            return { canceled: true, data: null };
        });
    }

    /**
     * Placeholder quota fetch — replace with generated DataService call after first build.
     * The CRT controller endpoint is: POST /Commerce/EmployeeQuota/GetEmployeeQuotaInfo
     */
    private getEmployeeQuota(
        employeeId: string,
        year: number,
        month: number
    ): Promise<ClientEntities.ICancelableDataResult<any>> {
        // TODO (Trainee Exercise): Replace this placeholder with the generated DataService call.
        // After building the Pos project, import from "DataService/DataServiceRequests.g" and call:
        //   return this.context.runtime.executeAsync(
        //       new EmployeeQuota.GetEmployeeQuotaInfoRequest(employeeId, year, month));
        //
        // For the training exercise, return a mock object so the rest of the flow can be tested:
        return Promise.resolve({
            canceled: false,
            data: {
                EmployeeId: employeeId,
                QuotaYear: year,
                QuotaMonth: month,
                MonthlyQuotaLimit: 500.00,
                UsedAmount: 150.00,
                RemainingAmount: 350.00,
                IsOfflineCache: false
            }
        });
    }

    /**
     * Quota is available: tag the cart with employee ID, apply 20% discount, confirm.
     */
    private applyEmployeeDiscountAsync(
        employeeId: string,
        quotaInfo: any,
        correlationId: string
    ): Promise<{ canceled: boolean }> {

        // Build the extension property to tag this cart as an employee purchase.
        // The CRT CheckoutCartQuotaUpdateTrigger reads this property post-checkout
        // to know which employee's quota to deduct.
        let extProp = new ProxyEntities.CommercePropertyClass();
        extProp.Key = EMPLOYEE_ID_EXT_PROP_KEY;
        extProp.Value = new ProxyEntities.CommercePropertyValueClass();
        extProp.Value.StringValue = employeeId;

        return this.context.runtime.executeAsync(
            new GetCurrentCartClientRequest<GetCurrentCartClientResponse>(correlationId)
        ).then((cartResult) => {
            if (cartResult.canceled || !cartResult.data.result) {
                return { canceled: true };
            }

            const cart: ProxyEntities.Cart = cartResult.data.result;

            // Save extension property on cart
            const saveExtReq = new SaveExtensionPropertiesOnCartClientRequest<SaveExtensionPropertiesOnCartClientResponse>(
                [extProp], correlationId);

            return this.context.runtime.executeAsync(saveExtReq).then(() => {
                // Apply 20% total discount. This creates a manual discount line on the cart.
                // Note: If a discount is already applied, this may conflict. Trainees:
                // add a check for existing discounts as an enhancement exercise.
                const discountReq = new TotalDiscountPercentOperationRequest<TotalDiscountPercentOperationResponse>(
                    cart, correlationId, EMPLOYEE_DISCOUNT_PERCENT);

                return this.context.runtime.executeAsync(discountReq);
            }).then((discountResult) => {
                if (discountResult.canceled) {
                    return { canceled: true };
                }

                // Show confirmation to cashier
                const msgOptions: IMessageDialogOptions = {
                    title: "Employee Purchase",
                    message: `20% staff discount applied for employee ${employeeId}.\n` +
                             `Remaining quota this month: $${quotaInfo.RemainingAmount.toFixed(2)}` +
                             (quotaInfo.IsOfflineCache ? "\n\n[Offline cache — sync recommended]" : ""),
                    button1: { id: "btnOk", label: "OK", isPrimary: true, result: "OK" }
                };

                return this.context.runtime.executeAsync(
                    new ShowMessageDialogClientRequest<ShowMessageDialogClientResponse>(msgOptions)
                ).then(() => ({ canceled: false }));
            });
        });
    }

    /**
     * Quota exhausted: show manager override dialog.
     * Manager can approve a full-price purchase or cancel the employee purchase flow.
     */
    private handleQuotaExceededAsync(
        employeeId: string,
        quotaInfo: any,
        correlationId: string
    ): Promise<{ canceled: boolean }> {

        let exceededDialog = new QuotaExceededDialog();

        return exceededDialog.open({
            employeeId,
            usedAmount:  quotaInfo.UsedAmount,
            quotaLimit:  quotaInfo.MonthlyQuotaLimit
        }).then((result) => {
            if (result.canceled || !result.managerOverrideApproved) {
                return { canceled: true };
            }

            // Manager approved: allow sale at full price — still tag cart with employee ID
            // for audit purposes (the CRT trigger will record the override transaction).
            let extProp = new ProxyEntities.CommercePropertyClass();
            extProp.Key = EMPLOYEE_ID_EXT_PROP_KEY;
            extProp.Value = new ProxyEntities.CommercePropertyValueClass();
            extProp.Value.StringValue = employeeId;

            const saveExtReq = new SaveExtensionPropertiesOnCartClientRequest<SaveExtensionPropertiesOnCartClientResponse>(
                [extProp], correlationId);

            return this.context.runtime.executeAsync(saveExtReq)
                .then(() => ({ canceled: false }));
        });
    }
}
