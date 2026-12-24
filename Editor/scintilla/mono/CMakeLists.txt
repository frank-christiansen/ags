# Builds the Scintilla control used by the Editor when it runs under Mono.
#   cmake -S Editor/scintilla/mono -B build && cmake --build build
cmake_minimum_required(VERSION 3.13)

project(agsscintilla LANGUAGES CXX)

if(NOT CMAKE_BUILD_TYPE AND NOT CMAKE_CONFIGURATION_TYPES)
    set(CMAKE_BUILD_TYPE Release)
endif()

find_package(PkgConfig REQUIRED)
pkg_check_modules(PANGOCAIRO REQUIRED IMPORTED_TARGET pangocairo)

set(SCINTILLA_DIR ${CMAKE_CURRENT_SOURCE_DIR}/..)

file(GLOB SCINTILLA_SOURCES
    ${SCINTILLA_DIR}/src/*.cxx
    ${SCINTILLA_DIR}/lexlib/*.cxx
    ${SCINTILLA_DIR}/lexers/*.cxx
)

add_library(agsscintilla SHARED
    PlatMono.cxx
    PlatMono.h
    ScintillaMono.cxx
    ${SCINTILLA_SOURCES}
)

target_include_directories(agsscintilla PRIVATE
    ${SCINTILLA_DIR}/include
    ${SCINTILLA_DIR}/lexlib
    ${SCINTILLA_DIR}/src
)

target_compile_definitions(agsscintilla PRIVATE
    SCINTILLA_MONO
    SCI_LEXER
    # Used by ContractionState.cxx, only known to the Microsoft compiler
    __nullptr=nullptr
)

set_target_properties(agsscintilla PROPERTIES
    CXX_STANDARD 17
    CXX_STANDARD_REQUIRED ON
    CXX_EXTENSIONS OFF
    CXX_VISIBILITY_PRESET hidden
    VISIBILITY_INLINES_HIDDEN ON
)

target_link_libraries(agsscintilla PRIVATE PkgConfig::PANGOCAIRO)
