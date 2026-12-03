# Stage 307 · COM cookie lookup dispatch

The fixture calls a stdcall vtable slot with the receiver, an unsigned cookie, an identifier pointer, and a `void**` output. Windows x86 uses the actual Global Interface Table for the live, missing, and revoked cookie cases. A separate unmanaged callback tests the one-word managed result wrapper. Node and Edge run the same compiled fixture against registered callbacks through the browser launcher.

```text
npm run demo -- stage-307-com-cookie-lookup
```

The outcomes preserve the HRESULT, unsigned cookie value, and pointer written through the last argument. The route rejects a receiver registered for another dispatch signature. Since [decision 0148](../../docs/decisions/0148-unmanaged-vtable-calls.md), the call reaches the COM registry through the word-ABI `standardwasm:native-call` import, so a `uint*` output (one pointer word, like `void**`) compiles as the CLR accepts it. The browser fixture supplies callbacks for this test. Browser COM creation and full interface-table lifecycle are separate from this compiler and dispatch stage.
