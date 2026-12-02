// Decision 0150 (Stage 418), lane E of #329: the accessibility entries the WinForms reference app binds before
// its first idle (lane F's Stage 401 capture): OLEACC CreateStdAccessibleObject and LresultFromObject, and
// UIAutomationCore UiaClientsAreListening and UiaRaiseAutomationEvent.
//
// A launch has no assistive technology attached: no UI Automation client listens, and no MSAA client sends
// WM_GETOBJECT. UiaClientsAreListening therefore reports FALSE, so WinForms raises no UIA events. (Windows
// often reports TRUE, because system components listen; Stage 418 records that as a profile difference.)
// The other entries answer the inputs Windows rejects with its recorded codes. Creating or marshalling an
// accessible object needs a COM object model of the window, which is not modelled, so those calls are
// diagnosed.
import { nativeBytes } from "../../scripts/native-imports.mjs";

const eInvalidArg = 0x80070057 | 0, eFail = 0x80004005 | 0;

export function createAccessibilityRegistry() {
    return {
        // CreateStdAccessibleObject(hwnd, idObject, riid, ppvObject): a null ppvObject is E_INVALIDARG; a null
        // window is E_FAIL with the output cleared.
        "oleacc!CreateStdAccessibleObject": (state, window, objectId, iid, result) => {
            if ((result >>> 0) === 0) return eInvalidArg;
            if ((window >>> 0) === 0) {
                new DataView(nativeBytes(state, result, 4).buffer).setUint32(result >>> 0, 0, true);
                return eFail;
            }
            throw new Error("StandardWasm: oleacc CreateStdAccessibleObject for window " + window +
                " is not modelled: a launch has no MSAA object model.");
        },
        // LresultFromObject(riid, wParam, punk): a null object is E_INVALIDARG.
        "oleacc!LresultFromObject": (state, iid, wParam, unknown) => {
            if ((unknown >>> 0) === 0) return eInvalidArg;
            throw new Error("StandardWasm: oleacc LresultFromObject is not modelled: a launch has no MSAA clients to marshal to.");
        },
        "uiautomationcore!UiaClientsAreListening": () => 0,
        // UiaRaiseAutomationEvent(pProvider, id): a null provider is E_INVALIDARG.
        "uiautomationcore!UiaRaiseAutomationEvent": (state, provider, eventId) => {
            if ((provider >>> 0) === 0) return eInvalidArg;
            throw new Error("StandardWasm: uiautomationcore UiaRaiseAutomationEvent " + eventId +
                " is not modelled; UiaClientsAreListening reports that no client listens in a launch.");
        },
    };
}
