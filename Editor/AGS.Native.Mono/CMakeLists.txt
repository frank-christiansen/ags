# Native library used by the Editor when it runs on Mono;
# replaces the C++/CLI AGS.Native, which is only available on Windows.
add_library(agsnative SHARED
    ../Native/ac/actiontype.cpp
    ../Native/ac/actiontype.h
    ../Native/ac/scriptmodule.cpp
    ../Native/ac/scriptmodule.h
    ../Native/acgui_agsnative.cpp
    agsnative_mono.cpp
    audioplayer.cpp
    constants.inl
    datastream.h
    gameimport.inl
    winalleg_mono.h
)

set_target_properties(agsnative PROPERTIES
    CXX_STANDARD 11
    CXX_EXTENSIONS NO
    CXX_VISIBILITY_PRESET hidden
    C_VISIBILITY_PRESET hidden
)

target_include_directories(agsnative PRIVATE ../Native)
target_compile_options(agsnative PRIVATE -Wno-unknown-pragmas -Wno-write-strings)
target_link_libraries(agsnative PRIVATE
    AGS::Common
    AGS::Compiler
    ${SDL2_LIBRARY}
    SDL2_sound::SDL2_sound
)
target_link_options(agsnative PRIVATE -Wl,-Bsymbolic -Wl,--exclude-libs,ALL -Wl,--no-undefined)
