#!/bin/sh
# Однофайловый самодостаточный EXE (на Windows: dotnet publish с теми же параметрами)
P="-c Release --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none"
${DOTNET:-dotnet} publish $P $EXTRA -o "${1:-publish}"
