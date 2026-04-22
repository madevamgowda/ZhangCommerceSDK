import * as Triggers from "PosApi/Extend/Triggers/TransactionTriggers";
import {
    ShowMessageDialogClientRequest,
    ShowMessageDialogClientResponse,
    IMessageDialogOptions
} from "PosApi/Consume/Dialogs";

/**
 * POS-side post-checkout trigger: shows a confirmation message to the cashier
 * after an employee purchase completes.
 *
 * IMPORTANT: The actual quota deduction happens SERVER-SIDE in the CRT
 * CheckoutCartQuotaUpdateTrigger (OnExecuted on CheckoutCartRequest).
 * This POS trigger is client-side only — it reads extension properties
 * from the completed sales order and shows a confirmation.
 *
 * TRAINING NOTES FOR F&O DEVELOPERS:
 *   - PostCartCheckoutTrigger fires after the server confirms the transaction.
 *   - options.salesOrder contains the completed order, including all extension
 *     properties that were on the cart at checkout time.
 *   - Do NOT perform business logic in this trigger. It is for UI feedback only.
 *     Business logic (quota deduction, validation) belongs in CRT handlers.
 *   - This trigger is registered in manifest.json under components.extend.triggers.
 *     The triggerType "PostCartCheckout" is a built-in POS trigger type.
 *
 *   SPLIT RESPONSIBILITY PATTERN:
 *     POS trigger  → UI confirmation ("Quota updated for employee X")
 *     CRT trigger  → Actual quota deduction via RTS or channel DB update
 *   This pattern avoids race conditions and ensures quota deduction happens
 *   even if the POS is closed immediately after checkout.
 */
export default class PostCartCheckoutQuotaDeductTrigger extends Triggers.PostCartCheckoutTrigger {

    private static readonly EMPLOYEE_ID_PROP_KEY = "GHZ_EMPLOYEE_PURCHASE_EMPLOYEEID";

    public execute(options: Triggers.IPostCartCheckoutTriggerOptions): Promise<void> {

        const salesOrder = options.salesOrder;
        if (!salesOrder || !salesOrder.ExtensionProperties) {
            return Promise.resolve();
        }

        // Find the employee ID extension property on the completed order
        const empProp = salesOrder.ExtensionProperties.find(
            (p) => p.Key === PostCartCheckoutQuotaDeductTrigger.EMPLOYEE_ID_PROP_KEY
        );

        const employeeId = empProp?.Value?.StringValue;
        if (!employeeId) {
            // Not an employee purchase — nothing to show
            return Promise.resolve();
        }

        const msgOptions: IMessageDialogOptions = {
            title: "Employee Purchase Complete",
            message: `Transaction recorded for employee ${employeeId}.\nMonthly quota has been updated in HQ.`,
            button1: { id: "btnOk", label: "OK", isPrimary: true, result: "OK" }
        };

        return this.context.runtime.executeAsync(
            new ShowMessageDialogClientRequest<ShowMessageDialogClientResponse>(msgOptions)
        ).then(() => Promise.resolve());
    }
}
