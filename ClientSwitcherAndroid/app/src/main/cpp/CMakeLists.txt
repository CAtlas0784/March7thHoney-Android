cmake_minimum_required(VERSION 3.22.1)
project(m7switcher LANGUAGES CXX)

add_library(
    m7switcher
    SHARED
    m7switcher.cpp
)

find_library(log-lib log)

target_link_libraries(
    m7switcher
    ${log-lib}
)
