import {
    ExtensionTemplatedDialogBase,
    ITemplatedDialogOptions
} from "PosApi/Create/Dialogs";
import ko from "knockout";

export interface IQuotaExceededOptions {
    employeeId: string;
    usedAmount: number;
    quotaLimit: number;
}

export interface IQuotaExceededResult {
    canceled: boolean;
    managerOverrideApproved: boolean;
}

/**
 * Dialog shown when an employee's monthly quota is fully exhausted.
 * Presents two options: manager override (full-price purchase) or cancel.
 *
 * TRAINING NOTES FOR F&O DEVELOPERS:
 *   - KnockoutJS (ko.observable) is used for reactive data binding.
 *     The data-bind attributes in the HTML template bind to observables defined here.
 *     ko.applyBindings(this, element) must be called in onReady() to activate bindings.
 *   - The dialog has two "primary" buttons from a business logic perspective.
 *     "Cancel" is isPrimary:true (red/prominent) because it is the safer default.
 *     "Manager Override" is isPrimary:false (secondary style) — requires deliberate choice.
 *   - This dialog is intentionally not pre-populated with a manager credential field.
 *     Manager override in real implementations typically fires a separate
 *     ManagerOverrideOperationRequest (built-in POS operation) before this dialog.
 *     That is left as Trainee Exercise 4 (Manager Override Audit Log).
 */
export default class QuotaExceededDialog extends ExtensionTemplatedDialogBase {

    public warningMessage: ko.Observable<string>;
    public usedAmountText: ko.Observable<string>;
    public limitText: ko.Observable<string>;

    private _resolve: (result: IQuotaExceededResult) => void;

    constructor() {
        super();
        this.warningMessage = ko.observable("");
        this.usedAmountText = ko.observable("");
        this.limitText = ko.observable("");
    }

    public onReady(element: HTMLElement): void {
        ko.applyBindings(this, element);
    }

    public open(options: IQuotaExceededOptions): Promise<IQuotaExceededResult> {
        this.warningMessage(
            `Employee ${options.employeeId} has reached their monthly purchase quota.`
        );
        this.usedAmountText(`$${options.usedAmount.toFixed(2)}`);
        this.limitText(`$${options.quotaLimit.toFixed(2)}`);

        return new Promise<IQuotaExceededResult>((resolve) => {
            this._resolve = resolve;

            const dialogOptions: ITemplatedDialogOptions = {
                title: "Quota Exceeded — Manager Approval Required",
                onCloseX: (): boolean => {
                    resolve({ canceled: true, managerOverrideApproved: false });
                    return true;
                },
                button1: {
                    id: "btnManagerOverride",
                    label: "Manager Override (Full Price)",
                    isPrimary: false,
                    onClick: (): boolean => {
                        resolve({ canceled: false, managerOverrideApproved: true });
                        return true;
                    }
                },
                button2: {
                    id: "btnCancel",
                    label: "Cancel Transaction",
                    isPrimary: true,
                    onClick: (): boolean => {
                        resolve({ canceled: true, managerOverrideApproved: false });
                        return true;
                    }
                }
            };

            this.openDialog(dialogOptions);
        });
    }
}
