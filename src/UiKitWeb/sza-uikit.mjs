/* Sza.UiKit.Web - ES-module entry (FMSWIN-0578, stage C-3), version 0.1.0.
   The implementation lives in sza-uikit.js, which is a valid module body as
   well as a classic script (no module-only constructs inside), so the two
   entry points can never drift apart. Loading this file registers the same
   custom elements and exposes the same window.SzaUiKit surface; it re-exports
   them for programmatic use on pages that serve modules. */
import './sza-uikit.js';

const SzaUiKit = window.SzaUiKit;

export { SzaUiKit };
export default SzaUiKit;
