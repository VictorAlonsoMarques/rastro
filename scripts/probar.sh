#!/bin/bash
# Publica en dist/ y recorre la app fuera de pantalla con el motor de pruebas.
cd "$(dirname "$0")/.."
dotnet publish src/Rastro -c Release -r win-x64 --self-contained false -p:PublishReadyToRun=true -p:DebugType=none -o dist/Rastro -v q -nologo 2>&1 | grep -E 'error|warn' | sort -u | cut -c1-260
timeout 75 dist/Rastro/Rastro.exe --instancia RastroDev --datos 'C:\Claude\rastro\.datos\ui' --probar 'C:\Claude\rastro\.datos\fotos' 2>&1 | head -20
cat .datos/fotos/prueba.txt
