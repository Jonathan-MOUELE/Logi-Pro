# OpenCraft Studio — Custom GPU Transitions (SkSL / gl-transitions MIT)

Déposez vos fichiers `.sksl` dans ce dossier (ou dans `%APPDATA%\OpenCraft Studio\Presets\Transitions\`) pour les charger automatiquement au démarrage.

Uniforms disponibles :
- `uniform shader u_from;`
- `uniform shader u_to;`
- `uniform float2 u_resolution;`
- `uniform float u_progress;` (`0.0` -> `1.0`)
- Helpers : `getFrom(float2 uv, float2 res)`, `getTo(float2 uv, float2 res)`, `hash12(float2 p)`, `noise2(float2 p)`

Licence : les 49 transitions inspirées de `gl-transitions` intégrées dans OpenCraft Studio sont distribuées sous licence MIT.
