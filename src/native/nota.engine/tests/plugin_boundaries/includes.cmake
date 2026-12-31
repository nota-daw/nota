# SPDX-License-Identifier: AGPL-3.0-only
# Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

function(check_includes module forbidden)
    set(root "${CMAKE_CURRENT_LIST_DIR}/../../modules/${module}")
    file(GLOB_RECURSE sources "${root}/*.h" "${root}/*.cpp" "${root}/*.mm")
    foreach(source IN LISTS sources)
        file(STRINGS "${source}" violations REGEX "^[ \t]*#[ \t]*include[ \t]*[<\"](${forbidden})")
        if(violations)
            message(FATAL_ERROR "${source} crosses a plug-in boundary with ${violations}")
        endif()
    endforeach()
endfunction()

check_includes(engine "nota/(pluginscanner/|plugins/(PluginSystem|PluginCatalog|PluginFormatRegistry|PluginHost|IPluginHostBackend|IHostedPluginInstance|IPluginCatalog|IPluginFormatBackend))")
check_includes(plugins/src/hosting "nota/(pluginscanner/|plugins/(PluginCatalog|IPluginCatalog|PluginSystem))")
check_includes(plugins/src/backends "nota/(pluginscanner/|plugins/(PluginCatalog|IPluginCatalog|PluginSystem))")
check_includes(plugins/src/ara "nota/(pluginscanner/|plugins/(PluginCatalog|IPluginCatalog|PluginSystem))")
check_includes(pluginscanner "nota/(plugins/(PluginSystem|DefaultPluginHost|PluginHost|IPluginHostBackend|IHostedPluginInstance)|dsp/PluginContracts)")
check_includes(pluginscanner/src/worker "nota/plugins/(PluginCatalog|IPluginCatalog|PluginFormatRegistry|PluginHost|PluginSystem|DefaultPluginHost|IPluginHostBackend|IHostedPluginInstance)")
check_includes(c_abi "nota/plugins/(PluginCatalog|PluginFormatRegistry|PluginHost|IPluginHostBackend|IHostedPluginInstance)")
