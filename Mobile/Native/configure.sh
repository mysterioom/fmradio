#!/usr/bin/env bash
set -euo pipefail
src=${1:?welle.io checkout required}
cp "$(dirname "$0")/receiver.cpp" "$src/"
# The factory references Qt's Android activity. This frontend instantiates rtl_tcp directly.
sed -i '/^    src\/input\/input_factory.cpp$/d' "$src/CMakeLists.txt"
cat >> "$src/CMakeLists.txt" <<'CMAKE'

add_executable(fm_dab receiver.cpp)
target_link_libraries(fm_dab PRIVATE welle)
if(CMAKE_SYSTEM_NAME STREQUAL "Android")
    target_link_libraries(fm_dab PRIVATE log)
    target_link_options(fm_dab PRIVATE "-Wl,-z,max-page-size=16384")
endif()
CMAKE
