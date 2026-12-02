#include <stdint.h>

// The PAL's static ICU shim (pal_icushim_static.c) installs the data with udata_setCommonData and
// records that it did. GlobalizationNative_LoadICU and GetICUVersion report 0 until it has, so the
// data must go through the shim rather than straight to ICU.
extern int32_t mono_wasm_load_icu_data(const void* data);

// Returns 0 on success, as the earlier udata_setCommonData wrapper did.
int32_t installIcuData(const void* data)
{
    return mono_wasm_load_icu_data(data) ? 0 : 1;
}
