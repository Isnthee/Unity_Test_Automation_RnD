"""Windows-only hidden player isolation. No access to the interactive desktop."""
import ctypes as c
from ctypes import wintypes as w
import os
from contextlib import contextmanager
import subprocess

U = c.WinDLL('user32', use_last_error=True)
K = c.WinDLL('kernel32', use_last_error=True)
H, D, P, S = w.HANDLE, w.DWORD, c.c_void_p, w.LPCWSTR


def bind(lib, name, result, *args):
    f = getattr(lib, name)
    f.restype, f.argtypes = result, args
    return f


def require(value):
    if not value:
        raise c.WinError(c.get_last_error())
    return value


class Startup(c.Structure):
    _fields_ = [('cb', D), ('reserved', S), ('desktop', S), ('title', S),
                ('position_size_fill', D * 7), ('flags', D), ('show', w.WORD),
                ('extra', w.WORD), ('buf', P), ('stdin', H), ('stdout', H), ('stderr', H)]


class Info(c.Structure):
    _fields_ = [('process', H), ('thread', H), ('pid', D), ('tid', D)]


get_station = bind(U, 'GetProcessWindowStation', H)
set_station = bind(U, 'SetProcessWindowStation', w.BOOL, H)
make_station = bind(U, 'CreateWindowStationW', H, S, D, D, P)
get_info = bind(U, 'GetUserObjectInformationW', w.BOOL, H, c.c_int, P, D, P)
close_station = bind(U, 'CloseWindowStation', w.BOOL, H)
make_desktop = bind(U, 'CreateDesktopW', H, S, S, P, D, D, P)
close_desktop = bind(U, 'CloseDesktop', w.BOOL, H)
start = bind(K, 'CreateProcessW', w.BOOL, S, w.LPWSTR, P, P, w.BOOL, D, P, S,
             c.POINTER(Startup), c.POINTER(Info))
wait = bind(K, 'WaitForSingleObject', D, H, D)
close = bind(K, 'CloseHandle', w.BOOL, H)
exit_code = bind(K, 'GetExitCodeProcess', w.BOOL, H, c.POINTER(D))
terminate = bind(K, 'TerminateProcess', w.BOOL, H, D)


@contextmanager
def private_desktop():
    old = require(get_station())
    station = require(make_station(None, 0, 0x37f, None))
    desk = None
    try:
        name, flags = c.create_unicode_buffer(512), (D * 3)()
        require(get_info(station, 2, name, c.sizeof(name), None))
        require(get_info(station, 1, flags, c.sizeof(flags), None))
        if not name.value or name.value.lower() == 'winsta0' or flags[2] & 1:
            raise RuntimeError('Expected noninteractive station')
        require(set_station(station))
        label = 'FinalQA_' + str(os.getpid())
        desk = require(make_desktop(label, None, None, 0, 0x01ff, None))
        yield name.value + chr(92) + label
    finally:
        if desk:
            close_desktop(desk)
        require(set_station(old))
        close_station(station)


class Player:
    def __init__(self, path, args, desktop):
        if path.name.lower() != 'finalqa.exe':
            raise ValueError('Expected the FinalQA test player')
        setup, result = Startup(), Info()
        setup.cb, setup.desktop, setup.flags = c.sizeof(setup), desktop, int(desktop is not None)
        command = c.create_unicode_buffer(subprocess.list2cmdline([str(path), *args]))
        require(start(str(path), command, None, None, False, subprocess.CREATE_NO_WINDOW,
                      None, str(path.parent), c.byref(setup), c.byref(result)))
        close(result.thread)
        self.handle = result.process

    def status(self, ms=0):
        code = wait(self.handle, ms)
        if code == 258:
            return None
        if code:
            raise c.WinError(c.get_last_error())
        rc = D()
        require(exit_code(self.handle, c.byref(rc)))
        return rc.value

    def dispose(self):
        try:
            if self.status(3000) is None:
                require(terminate(self.handle, 1))
                wait(self.handle, 5000)
        finally:
            close(self.handle)
