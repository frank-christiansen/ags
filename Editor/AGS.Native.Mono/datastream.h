//=============================================================================
//
// Adventure Game Studio (AGS)
//
// Copyright (C) 1999-2011 Chris Jones and 2011-2026 various contributors
// The full list of copyright holders can be found in the Copyright.txt
// file, which is part of this source code distribution.
//
// The AGS source code is provided under the Artistic License 2.0.
// A copy of this license can be found in the file License.txt and at
// https://opensource.org/license/artistic-2-0/
//
//=============================================================================
//
// Binary streams used for passing structured data between native and managed code.
// Counterparts of these are NativeReader and NativeWriter in NativeData.cs.
//
//=============================================================================
#ifndef __AGS_NATIVE_MONO__DATASTREAM_H
#define __AGS_NATIVE_MONO__DATASTREAM_H

#include <stdexcept>
#include <string>
#include <string.h>
#include <stdint.h>
#include "util/string.h"

class DataOut
{
public:
    void Clear() { _buf.clear(); }
    void Int(int32_t v) { _buf.append(reinterpret_cast<const char*>(&v), sizeof(v)); }
    void Bool(bool v) { Int(v ? 1 : 0); }
    void Bytes(const void *data, size_t len)
    {
        Int(static_cast<int32_t>(len));
        _buf.append(static_cast<const char*>(data), len);
    }
    void Str(const char *s) { Bytes(s, strlen(s)); }
    void Str(const AGS::Common::String &s) { Str(s.GetCStr()); }

    const char *GetData() const { return _buf.data(); }
    size_t GetLength() const { return _buf.size(); }

private:
    std::string _buf;
};

class DataIn
{
public:
    DataIn(const void *data, int len)
        : _ptr(static_cast<const char*>(data)), _end(_ptr + len) {}

    int Int()
    {
        int32_t v;
        memcpy(&v, Take(sizeof(v)), sizeof(v));
        return v;
    }
    bool Bool() { return Int() != 0; }
    AGS::Common::String Str()
    {
        const int len = Int();
        const char *s = Take(len);
        // Text ends at the null terminator, same as for a C string
        return AGS::Common::String(s, strnlen(s, len));
    }

private:
    const char *Take(int len)
    {
        if (len < 0 || len > _end - _ptr)
            throw std::runtime_error("Internal error: unexpected end of data passed to the native library.");
        const char *at = _ptr;
        _ptr += len;
        return at;
    }

    const char *_ptr;
    const char *_end;
};

#endif // __AGS_NATIVE_MONO__DATASTREAM_H
