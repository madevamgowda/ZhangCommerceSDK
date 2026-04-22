import {
    ExtensionTemplatedDialogBase,
    ITemplatedDialogOptions
} from "PosApi/Create/Dialogs";
import { IAlphanumericNumPad, IAlphanumericNumPadOptions } from "PosApi/Consume/Controls";

export interface IEmployeeIdInputResult {
    canceled: boolean;
    employeeId?: string;
}

/**
 * Dialog that collects an employee ID via an alphanumeric numpad.
 * Supports both manual keyboard entry and badge scanner (MSR) input.
 *
 * TRAINING NOTES FOR F&O DEVELOPERS:
 *   - ExtensionTemplatedDialogBase is the base class for all custom POS dialogs
 *     that use an HTML template. The HTML is declared in EmployeeIdInputDialog.html.
 *   - IAlphanumericNumPad is created via context.controlFactory.create().
 *     This is the ONLY supported way to get a numpad — do not create raw HTML inputs.
 *     The controlFactory wires up the POS input broker (handles barcode scanners,
 *     MSR devices, and keyboard remapping automatically).
 *   - openDialog() must be called with ITemplatedDialogOptions to render the dialog.
 *     The button handlers resolve the Promise returned by open().
 *   - The "EnterPressed" event fires when the cashier presses Enter on the numpad,
 *     allowing badge scanners that send Enter after the barcode to auto-confirm.
 */
export default class EmployeeIdInputDialog extends ExtensionTemplatedDialogBase {

    private _numPad: IAlphanumericNumPad;
    private _enteredId: string = "";
    private _resolve: (value: IEmployeeIdInputResult) => void;

    public onReady(element: HTMLElement): void {
        const numPadOptions: IAlphanumericNumPadOptions = {
            globalInputBroker: this.numPadInputBroker,
            label: "Employee ID",
            value: ""
        };

        const numPadRoot = element.querySelector("#ghzEmployeeIdNumPad") as HTMLElement;
        this._numPad = this.context.controlFactory.create(
            this.context.logger.getNewCorrelationId(),
            "AlphanumericNumPad",
            numPadOptions,
            numPadRoot
        );

        // Update the captured value as the cashier types
        this._numPad.addEventListener("ValueChanged", (event: { value: string }) => {
            this._enteredId = event.value;
        });

        // Badge scanners typically append Enter after the barcode — auto-confirm on Enter
        this._numPad.addEventListener("EnterPressed", () => {
            if (this._resolve) {
                this._resolve({ canceled: false, employeeId: this._enteredId });
                this.closeDialog();
            }
        });
    }

    public open(): Promise<IEmployeeIdInputResult> {
        return new Promise<IEmployeeIdInputResult>((resolve) => {
            this._resolve = resolve;

            const options: ITemplatedDialogOptions = {
                title: "Employee Purchase — Enter Employee ID",
                onCloseX: (): boolean => {
                    resolve({ canceled: true });
                    return true;
                },
                button1: {
                    id: "btnConfirm",
                    label: "Confirm",
                    isPrimary: true,
                    onClick: (): boolean => {
                        resolve({ canceled: false, employeeId: this._enteredId });
                        return true;
                    }
                },
                button2: {
                    id: "btnCancel",
                    label: "Cancel",
                    isPrimary: false,
                    onClick: (): boolean => {
                        resolve({ canceled: true });
                        return true;
                    }
                }
            };

            this.openDialog(options);
        });
    }
}
