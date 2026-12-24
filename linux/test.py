#!/usr/bin/env python3
# SPDX-License-Identifier: GPL-2.0-or-later
"""Testler gerçek direksiyona dokunmaz: sahte aygıt (pty) ve varsa çekirdeğin sanal HID aygıtını kullanır.
Kullanım: xvfb-run python3 test.py [ekran-görüntüsü-klasörü]"""
import json
import os
import select
import struct
import sys
import tempfile
import threading
import time
import tty
import unittest

import g29_wheel_settings as g

SHOTS = sys.argv.pop() if len(sys.argv) > 1 and os.path.isdir(sys.argv[-1]) else None
# G29 ile aynı düzen: 12 bayt giriş, 16 bayt çıkış, joystick.
DESCRIPTOR = bytes.fromhex("05010904a101" "1500" "26ff00" "7508" "950c" "0930" "8102"
                           "0600ff" "0901" "9510" "9102" "c0")
CENTER = bytes([8, 0, 0, 0, 0x1B, 0x81, 255, 255, 255, 128, 128, 148])


def wait(condition, seconds=4):
    end = time.time() + seconds
    while time.time() < end:
        if condition():
            return True
        time.sleep(0.02)
    return False


class FakeWheel:
    """sysfs klasörünü ve /dev/hidraw0 yerine geçen bir pty hazırlar."""

    def __init__(self, root, product="0000C24F", descriptor=DESCRIPTOR):
        self.sysfs, self.dev = os.path.join(root, "sys"), os.path.join(root, "dev")
        node = os.path.join(self.sysfs, "hidraw0", "device")
        os.makedirs(node, exist_ok=True)
        os.makedirs(self.dev, exist_ok=True)
        with open(os.path.join(node, "uevent"), "w") as f:
            f.write("DRIVER=logitech\nHID_ID=0003:0000046D:%s\nHID_NAME=G29\n" % product)
        with open(os.path.join(node, "report_descriptor"), "wb") as f:
            f.write(descriptor)
        self.link = os.path.join(self.dev, "hidraw0")
        self.received = b""
        self.plug()

    def plug(self):
        self.master, slave = os.openpty()
        tty.setraw(slave)
        if os.path.lexists(self.link):
            os.remove(self.link)
        os.symlink(os.ttyname(slave), self.link)
        self.slave = slave
        threading.Thread(target=self.pump, args=(self.master,), daemon=True).start()

    def pump(self, fd):
        # Beklerken fd kapatılırsa pty açık kalır; bu yüzden kısa aralıklarla bak.
        while self.master == fd:
            try:
                if select.select([fd], [], [], 0.02)[0]:
                    self.received += os.read(fd, 4096)
            except OSError:
                return

    def unplug(self):
        master, self.master = self.master, None
        time.sleep(0.1)
        os.remove(self.link)
        os.close(self.slave)
        os.close(master)

    def commands(self):
        r = self.received
        return [r[i:i + 17] for i in range(0, len(r), 17)]


def framed(settings):
    return [b"\0" + c.ljust(16, b"\0") for c in g.build_commands(settings)]


def state(commands):
    """Komutların direksiyonda bıraktığı son durum: açı, yay, direnç ve sürtünme için son komut."""
    slots = {}
    for c in commands:
        kind = c[1]
        if kind in (0xF8, 0xF5, 0xFE, 0x14):
            slots["range" if kind == 0xF8 else "spring" if kind != 0xFE else "spring values"] = c
        else:
            slots[kind & 0xF0] = c
    return slots


class Protocol(unittest.TestCase):
    def test_same_bytes_as_windows(self):
        def text(*s):
            return " | ".join("-".join("%02X" % b for b in c) for c in g.build_commands(g.make(*s)))
        self.assertEqual(text(900, 0, 0, 0), "F8-81-84-03-00-00-00 | F5-00-00-00-00-00-00 | "
                         "43-00-00-00-00-00-00 | 83-00-00-00-00-00-00")
        self.assertEqual(text(360, 100, 100, 100), "F8-81-68-01-00-00-00 | FE-0D-07-07-FF-00-00 | "
                         "14-00-00-00-00-00-00 | 41-0C-0F-00-0F-00-FF | 81-0E-FF-FF-FF-00-00")
        self.assertEqual(text(5000, 900, -5, -1), text(900, 100, 0, 0))

    def test_descriptor_and_input(self):
        self.assertEqual(g.parse_descriptor(DESCRIPTOR), (1, 4, 16))
        steer, gas, brake, clutch = g.parse_input(CENTER)
        self.assertAlmostEqual(steer, 0.0087, places=3)
        self.assertEqual((gas, brake, clutch), (0, 0, 0))
        self.assertIsNone(g.parse_input(b"\1\2"))


class Texts(unittest.TestCase):
    def test_complete(self):
        for key, (tr, en) in g.TEXTS.items():
            self.assertTrue(tr.strip() and en.strip(), key)
            self.assertEqual("{0}" in tr, "{0}" in en, key)


class StoreTest(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self.tmp.cleanup)
        self.path = os.path.join(self.tmp.name, "a", "p.json")
        g.Lang.current = "tr"

    def test_roundtrip_and_language(self):
        s = g.Store(self.path)
        s.profiles.append({"Name": "Şahsi İğne", "Settings": g.make(450, 61, 7, 3)})
        s.keep, s.language = True, "tr"
        s.save()
        r = g.Store(self.path)
        self.assertEqual(r.find("Şahsi İğne")["Settings"], g.make(450, 61, 7, 3))
        self.assertTrue(r.keep)
        g.Lang.current = "en"
        r.translate_defaults()
        self.assertEqual([p["Name"] for p in r.profiles],
                         ["Default", "Racing", "Formula", "Drift", "Truck", "Şahsi İğne"])
        self.assertEqual(r.selected, "Default")

    def test_broken_files(self):
        os.makedirs(os.path.dirname(self.path))
        for text in ("{bozuk", "[]", '{"Profiles":[]}', '{"Profiles":[{"Name":"x"}]}', "null",
                     '{"Profiles":[{"Name":"x","Settings":{"Range":"a"}}]}'):
            with open(self.path, "w") as f:
                f.write(text)
            self.assertEqual(len(g.Store(self.path).profiles), 5, text)
            with open(self.path + ".bak") as f:
                self.assertEqual(f.read(), text)

    def test_reads_windows_file(self):
        os.makedirs(os.path.dirname(self.path))
        with open(self.path, "w") as f:
            json.dump({"Profiles": [{"Name": "W", "Settings": g.make(540, 1, 2, 3)}],
                       "Selected": "W", "KeepApplied": True, "Language": None}, f)
        self.assertEqual(g.Store(self.path).find("w")["Settings"], g.make(540, 1, 2, 3))


class WheelTest(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self.tmp.cleanup)

    def start(self, fake):
        w = g.Wheel(fake.sysfs, fake.dev)
        self.addCleanup(w.stop)
        w.start()
        return w

    def test_connect_send_unplug_replug(self):
        fake = FakeWheel(self.tmp.name)
        w = self.start(fake)
        self.assertTrue(wait(lambda: w.status == "connected"), w.status + w.error)
        s = g.make(540, 30, 15, 5)
        w.apply(s)
        self.assertTrue(wait(lambda: fake.commands() == framed(s)), fake.commands())
        os.write(fake.master, CENTER)
        self.assertTrue(wait(lambda: w.input is not None))
        fake.unplug()
        self.assertTrue(wait(lambda: w.status != "connected"))
        self.assertTrue(w.thread.is_alive())
        fake.received = b""
        fake.plug()
        self.assertTrue(wait(lambda: w.status == "connected"))
        self.assertTrue(wait(lambda: fake.commands() == framed(s)), "ayar yeniden gönderilmedi")

    def test_keep_and_final_setting_on_stop(self):
        fake = FakeWheel(self.tmp.name)
        w = self.start(fake)
        w.apply(g.make(900, 10, 0, 0))
        self.assertTrue(wait(lambda: len(fake.commands()) == 5))
        w.keep = True
        self.assertTrue(wait(lambda: len(fake.commands()) == 8, 5), "3 sn sonra yinelenmedi")
        # Yinelemede oyunun kullanabileceği efekt yuvalarına dokunulmaz.
        self.assertEqual(fake.commands()[5:], framed(g.make(900, 10, 0, 0))[:3])
        w.keep = False
        last = g.make(270, 80, 0, 0)
        w.apply(last)
        w.stop()
        self.assertTrue(wait(lambda: fake.commands()[-3:] == framed(last)[:3]))

    def test_other_states(self):
        w = self.start(FakeWheel(self.tmp.name, product="0000C260"))
        self.assertTrue(wait(lambda: w.status == "ps4"))
        with tempfile.TemporaryDirectory() as d:  # G29'un joystick olmayan ikinci arabirimi
            w = self.start(FakeWheel(d, descriptor=bytes.fromhex("0600ff0901a101c0")))
            time.sleep(0.3)
            self.assertEqual(w.status, "disconnected")

    @unittest.skipIf(os.geteuid() == 0, "root her dosyayı açabilir")
    def test_permission(self):
        fake = FakeWheel(self.tmp.name)
        os.remove(fake.link)
        open(fake.link, "w").close()
        os.chmod(fake.link, 0)
        w = self.start(fake)
        self.assertTrue(wait(lambda: w.status == "permission"), w.status)


@unittest.skipUnless(os.access("/dev/uhid", os.W_OK), "/dev/uhid yok ya da izin yok")
class KernelTest(unittest.TestCase):
    """Gerçek çekirdek hidraw yolu. hid-logitech yalnızca USB aygıt kabul ettiği için başka bir ürün no kullanır."""
    PRODUCT = 0xCFFF

    def test_uhid(self):
        fd = os.open("/dev/uhid", os.O_RDWR)
        outputs = []

        def pump():
            while True:
                try:
                    e = os.read(fd, 4380)
                except OSError:
                    return
                kind = struct.unpack_from("<I", e)[0]
                if kind == 6:  # UHID_OUTPUT
                    size = struct.unpack_from("<H", e, 4 + 4096)[0]
                    outputs.append(e[4:4 + size])
                elif kind == 9:  # UHID_GET_REPORT
                    rid = struct.unpack_from("<I", e, 4)[0]
                    data = b"\0" + CENTER
                    os.write(fd, struct.pack("<IIHH", 10, rid, 0, len(data)) + data.ljust(4096, b"\0"))
        threading.Thread(target=pump, daemon=True).start()
        os.write(fd, struct.pack("<I128s64s64sHHIIII4096s", 11, b"Test wheel", b"", b"", len(DESCRIPTOR), 3,
                                 0x046D, self.PRODUCT, 0, 0, DESCRIPTOR))
        w = g.Wheel(product=self.PRODUCT)
        s = g.make(540, 30, 15, 5)
        w.apply(s)
        w.start()
        try:
            self.assertTrue(wait(lambda: w.status == "connected", 6), w.status + " " + w.error)
            self.assertTrue(wait(lambda: len(outputs) >= 5), outputs)
            self.assertEqual([o[-16:] for o in outputs[:5]], [f[1:] for f in framed(s)])
            print("ilk konum:", w.input, "rapor boyu:", len(outputs[0]))
            os.write(fd, struct.pack("<IH", 12, 12) + CENTER[:4] + b"\xff\xff\0" + CENTER[7:])
            self.assertTrue(wait(lambda: w.input and w.input[0] == 1 and w.input[1] == 1), w.input)
            os.write(fd, struct.pack("<I", 1))  # UHID_DESTROY: kablo çekildi
            self.assertTrue(wait(lambda: w.status != "connected"))
            self.assertTrue(w.thread.is_alive())
        finally:
            w.stop()
            os.close(fd)


@unittest.skipUnless(os.environ.get("DISPLAY"), "ekran yok")
class WindowTest(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self.tmp.cleanup)
        g.Lang.current = "tr"
        self.gtk = g.load_gtk()
        self.fake = FakeWheel(self.tmp.name)
        self.wheel = g.Wheel(self.fake.sysfs, self.fake.dev)
        self.addCleanup(self.wheel.stop)
        self.path = os.path.join(self.tmp.name, "cfg", "p.json")
        self.view = self.open()

    def open(self):
        view = g.MainWindow(self.gtk, None, self.wheel, g.Store(self.path))
        self.addCleanup(self.gtk[0].source_remove, view.timer)
        return view

    def spin(self, seconds=0.3):
        end = time.time() + seconds
        while time.time() < end:
            while self.gtk[1].events_pending():
                self.gtk[1].main_iteration()
            time.sleep(0.01)

    def shot(self, name):
        if not SHOTS:
            return
        from gi.repository import Gdk
        win = self.view.window.get_window()
        Gdk.pixbuf_get_from_window(win, 0, 0, win.get_width(), win.get_height()).savev(
            os.path.join(SHOTS, name + ".png"), "png", [], [])

    def answer(self, action, choice, name=None):
        """Soru açan işlemi çalıştırır, soruyu yanıtlar, düğme adlarını döner."""
        Gtk, seen = self.gtk[1], []

        def reply():
            for d in Gtk.Window.list_toplevels():
                if isinstance(d, Gtk.MessageDialog) and d.get_visible():
                    n = 0
                    while d.get_widget_for_response(n):
                        seen.append(d.get_widget_for_response(n).get_label())
                        n += 1
                    if name is not None:
                        entry = [c for c in d.get_message_area().get_children() if isinstance(c, Gtk.Entry)][0]
                        entry.set_text(name)
                    d.response(choice)
            return False
        self.gtk[0].timeout_add(200, reply)
        action()
        return seen

    def test_everything(self):
        v = self.view
        self.wheel.start()
        self.assertTrue(wait(lambda: self.wheel.status == "connected"))
        os.write(self.fake.master, CENTER)
        self.spin(0.5)
        self.shot("linux-tr")
        self.assertFalse(v.save_button.get_sensitive())
        self.assertFalse(v.allow.get_visible())

        v.scales["Spring"].set_value(73)
        self.assertEqual(v.values["Spring"].get_text(), "%73")
        self.assertTrue(v.save_button.get_sensitive())
        self.assertTrue(wait(lambda: state(self.fake.commands()) == state(framed(v.on_screen()))))
        v.save_button.clicked()
        self.assertEqual(g.Store(self.path).find("Varsayılan")["Settings"]["Spring"], 73)
        self.assertFalse(v.save_button.get_sensitive())

        v.profile_box.set_active(2)
        self.assertEqual(v.on_screen(), g.make(360, 40, 20, 0))
        self.assertEqual(g.Store(self.path).selected, "Formula")

        v.scales["Damper"].set_value(99)  # vazgeçince ne profil ne kaydırıcı değişir
        self.assertEqual(self.answer(lambda: v.profile_box.set_active(0), 2), ["Kaydet", "Kaydetme", "Vazgeç"])
        self.assertEqual((v.profile_box.get_active(), v.on_screen()["Damper"]), (2, 99))
        self.answer(lambda: v.profile_box.set_active(0), 1)
        self.assertEqual(v.on_screen()["Spring"], 73)

        v.language.set_active_id("en")
        self.spin()
        self.shot("linux-en")
        self.assertEqual((v.save_button.get_label(), v.profile_box.get_active_text(),
                          v.values["Spring"].get_text()), ("Save", "Default", "73%"))

        self.answer(v.save_as, 0, "Mine")
        self.assertEqual((v.profile_box.get_active_text(), len(v.store.profiles)), ("Mine", 6))
        self.assertEqual(self.answer(v.delete_current, 1), ["Delete", "Cancel"])
        self.assertEqual(len(v.store.profiles), 6)
        self.answer(v.delete_current, 0)
        self.assertEqual((v.profile_box.get_active_text(), len(v.store.profiles)), ("Default", 5))

        v.keep.set_active(True)
        again = self.open()
        self.assertEqual((again.language.get_active_id(), again.keep.get_active(), again.on_screen()["Spring"]),
                         ("en", True, 73))
        again.window.destroy()

        self.wheel.stop()
        self.wheel.status = "permission"
        self.spin()
        self.assertTrue(v.allow.get_visible())
        self.shot("linux-permission")


if __name__ == "__main__":
    unittest.main(verbosity=2)
