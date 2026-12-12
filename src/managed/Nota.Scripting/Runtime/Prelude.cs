// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The script globals written in JavaScript (contracts/script-api.md): tool() and the parameter
// helpers. Run before the user's script, in its own evaluation, so line numbers stay the
// script's. __declare is the host hook that receives the declaration, __listen the one that
// receives on(...) listeners (step 2).

namespace Nota.Scripting.Runtime;

internal static class Prelude
{
    public const string Source = """
        (function (g, declare, listen) {
          function p(type, extra) {
            var o = Object.assign({ type: type }, extra);
            Object.defineProperty(o, 'describe', { enumerable: false, value: function (d) { o.description = String(d); return o; } });
            return o;
          }
          g.number = function (min, max, def, unit) { return p('number', { min: min, max: max, default: def === undefined ? min : def, unit: unit }); };
          g.int = function (min, max, def) { return p('int', { min: min, max: max, default: def === undefined ? min : def }); };
          g.percent = function (def) { return p('number', { min: 0, max: 100, default: def === undefined ? 0 : def, unit: '%' }); };
          g.ms = function (min, max, def) { return p('number', { min: min, max: max, default: def === undefined ? min : def, unit: 'ms' }); };
          g.yesNo = function (def) { return p('bool', { default: !!def }); };
          g.text = function (def) { return p('text', { default: def === undefined ? '' : String(def) }); };
          g.choice = function (options, def) { return p('choice', { options: options, default: def === undefined ? options[0] : def }); };
          g.track = function () { return p('track', {}); };
          g.clip = function () { return p('clip', {}); };
          g.device = function () { return p('device', {}); };
          g.tool = function (decl) { declare(decl); return decl; };
          g.on = function (event, handler, options) { listen(String(event), handler, options === undefined ? {} : options); };
        })(globalThis, __declare, __listen);
        """;
}
