#!/usr/bin/env python3
# SPDX-License-Identifier: GPL-2.0-or-later
"""G29 Wheel Settings - Linux sürümü. Komutlar ve profil biçimi Windows sürümüyle aynıdır."""
import fcntl
import glob
import json
import locale
import os
import select
import shutil
import subprocess
import sys
import threading
import time

APP_ID = "io.github.burakkaraoglan84_cyber.G29WheelSettings"
TITLE = "G29 Wheel Settings"
RULE_PATH = "/etc/udev/rules.d/70-g29-wheel-settings.rules"
RULE = ('ACTION!="remove", SUBSYSTEM=="hidraw", ATTRS{idVendor}=="046d", '
        'ATTRS{idProduct}=="c24f", TAG+="uaccess"\n')

# ---------------------------------------------------------------- metinler: (Türkçe, English)
PROFILE_NAMES = [("Varsayılan", "Default"), ("Yarış", "Racing"), ("Formula", "Formula"),
                 ("Drift", "Drift"), ("Kamyon", "Truck")]
TEXTS = {
    "save": ("Kaydet", "Save"),
    "save_as": ("Farklı kaydet", "Save as"),
    "delete": ("Sil", "Delete"),
    "cancel": ("Vazgeç", "Cancel"),
    "dont_save": ("Kaydetme", "Don't save"),
    "overwrite": ("Üzerine yaz", "Overwrite"),
    "close": ("Kapat", "Close"),
    "throttle": ("Gaz", "Throttle"),
    "brake": ("Fren", "Brake"),
    "clutch": ("Debriyaj", "Clutch"),
    "Spring": ("Merkezleme sertliği", "Centering stiffness"),
    "SpringHint": ("Direksiyonu ortaya geri çeken yay. Yükseldikçe çevirmek zorlaşır.",
                   "The spring that pulls the wheel back to center. Higher is harder to turn."),
    "Damper": ("Dönüş direnci", "Damping"),
    "DamperHint": ("Hızlı çevirdikçe artan ağırlık. Titremeyi ve savrulmayı azaltır.",
                   "Weight that grows the faster you turn. Reduces shaking and overshoot."),
    "Friction": ("Sürtünme", "Friction"),
    "FrictionHint": ("Her hızda hissedilen sabit ağırlık. Hidroliksiz direksiyon hissi verir.",
                     "Constant weight at any speed. Feels like steering without power assist."),
    "Range": ("Dönüş açısı", "Rotation range"),
    "RangeHint": ("Direksiyonun bir uçtan diğerine toplam dönüşü.",
                  "Total rotation from one end to the other."),
    "keep": ("Oyun sırasında ayarları koru", "Keep settings while gaming"),
    "keep_hint": ("Oyun değiştirirse dönüş açısını ve merkezleme sertliğini 3 saniyede bir geri yükler. Uygulama açık kalmalı.",
                  "Restores rotation and centering every 3 seconds if a game changes them. Keep this app open."),
    "off": ("Kapalı", "Off"),
    "percent": ("%{0}", "{0}%"),
    "connected": ("G29 bağlı. Değişiklikler anında uygulanır.", "G29 connected. Changes apply instantly."),
    "switching": ("G29 hazırlanıyor.", "Preparing G29."),
    "ps4": ("G29 PS4 modunda. Anahtarı PS3 konumuna getirip USB'yi yeniden tak.",
            "G29 is in PS4 mode. Set its switch to PS3 and reconnect the USB cable."),
    "permission": ("G29 bağlı, ama erişim izni gerekiyor.", "G29 connected, but access permission is needed."),
    "error": ("Direksiyonla iletişim kurulamadı: {0}", "Can't communicate with the wheel: {0}"),
    "disconnected": ("Direksiyon bağlı değil. USB kablosunu ve güç adaptörünü tak.",
                     "Wheel not connected. Plug in the USB cable and the power adapter."),
    "allow": ("İzin ver", "Allow access"),
    "allow_failed": ("İzin verilemedi:\n\n{0}", "Access could not be granted:\n\n{0}"),
    "ask_save": ("“{0}” profilindeki değişiklikler kaydedilsin mi?", "Save the changes to the “{0}” profile?"),
    "ask_overwrite": ("“{0}” zaten var. Üzerine yazılsın mı?", "“{0}” already exists. Overwrite it?"),
    "ask_delete": ("“{0}” profili silinsin mi?", "Delete the “{0}” profile?"),
    "new_name": ("Yeni profilin adı", "Name of the new profile"),
    "save_failed": ("Ayarlar kaydedilemedi:\n\n{0}", "Settings could not be saved:\n\n{0}"),
}


def system_language():
    for var in ("LC_ALL", "LC_MESSAGES", "LANG"):
        value = os.environ.get(var)
        if value:
            return "tr" if value.lower().startswith("tr") else "en"
    return "en"


class Lang:
    current = system_language()


def T(key, *args):
    text = TEXTS[key][0 if Lang.current == "tr" else 1]
    return text.format(*args) if args else text


# ---------------------------------------------------------------- ayarlar ve profiller
def clamp(settings):
    def number(key, default, low, high):
        value = settings.get(key, default)
        if isinstance(value, bool) or not isinstance(value, (int, float)):
            raise ValueError(key)
        return max(low, min(high, int(value)))
    return {"Range": number("Range", 900, 40, 900), "Spring": number("Spring", 0, 0, 100),
            "Damper": number("Damper", 0, 0, 100), "Friction": number("Friction", 0, 0, 100)}


def make(wheel_range, spring, damper, friction):
    return {"Range": wheel_range, "Spring": spring, "Damper": damper, "Friction": friction}


def config_path():
    base = os.environ.get("XDG_CONFIG_HOME") or os.path.expanduser("~/.config")
    return os.path.join(base, "g29-wheel-settings", "profiles.json")


class Store:
    def __init__(self, path):
        self.path = path
        self.keep = False
        self.language = None
        self.defaults()
        if os.path.exists(path):
            try:
                self.read()
            except (ValueError, KeyError, TypeError, AttributeError):
                # Bozuk dosyayı silme, kenara koy.
                shutil.copyfile(path, path + ".bak")
                self.defaults()

    def defaults(self):
        i = 0 if Lang.current == "tr" else 1
        values = [make(900, 12, 0, 18), make(540, 30, 15, 0), make(360, 40, 20, 0),
                  make(900, 5, 0, 0), make(900, 35, 35, 15)]
        self.profiles = [{"Name": n[i], "Settings": v} for n, v in zip(PROFILE_NAMES, values)]
        self.selected = self.profiles[0]["Name"]

    def read(self):
        with open(self.path, encoding="utf-8") as f:
            data = json.load(f)
        profiles = [{"Name": str(p["Name"]), "Settings": clamp(p["Settings"])}
                    for p in data["Profiles"] if str(p["Name"]).strip()]
        if not profiles:
            raise ValueError("no profiles")
        self.profiles = profiles
        self.keep = data.get("KeepApplied") is True
        self.language = data.get("Language") if data.get("Language") in ("tr", "en") else None
        self.selected = data.get("Selected")
        if self.find(self.selected) is None:
            self.selected = profiles[0]["Name"]

    def find(self, name):
        for p in self.profiles:
            if name is not None and p["Name"].casefold() == name.casefold():
                return p
        return None

    def translate_defaults(self):
        """Kullanıcının dokunmadığı hazır profil adlarını seçili dile çevirir."""
        for tr, en in PROFILE_NAMES:
            source, target = (en, tr) if Lang.current == "tr" else (tr, en)
            p = self.find(source)
            if p is None or self.find(target) is not None:
                continue
            if self.selected == p["Name"]:
                self.selected = target
            p["Name"] = target

    def save(self):
        os.makedirs(os.path.dirname(self.path), exist_ok=True)
        tmp = self.path + ".tmp"
        with open(tmp, "w", encoding="utf-8") as f:
            json.dump({"Profiles": self.profiles, "Selected": self.selected,
                       "KeepApplied": self.keep, "Language": self.language},
                      f, ensure_ascii=False, indent=1)
        os.replace(tmp, self.path)


# ---------------------------------------------------------------- direksiyon komutları
def build_commands(settings, sent=None):
    """7 baytlık G29 komutları. Kaynak: Linux hid-lg4ff ve new-lg4ff sürücüleri.
    sent: en son gönderilen ayar. Oyunlar da efekt yuvalarını kullandığı için direnç ve sürtünme
    yuvalarına yalnızca değerleri değiştiğinde dokunulur; yoksa oyunun kuvvetleri kesilir."""
    s = clamp(settings)
    out = [(0xF8, 0x81, s["Range"] & 0xFF, s["Range"] >> 8)]
    if s["Spring"] == 0:
        out.append((0xF5,))
    else:
        mag = s["Spring"] * 0xFFFF // 100
        if mag <= 0xAAAA:
            a, b = 0x0C * mag, 0x80 * mag
        else:
            a = 0x0C * 0xAAAA + 0x06 * (mag - 0xAAAA)
            b = 0x80 * 0xAAAA + 0xFF * (mag - 0xAAAA)
        a >>= 1
        out.append((0xFE, 0x0D, a // 0xAAAA, a // 0xAAAA, b // 0xAAAA))
        out.append((0x14,))
    # Oyunlar genelde ilk efekt yuvalarını kullanır; çakışmayı azaltmak için son ikisi seçildi.
    if sent and sent["Damper"] == s["Damper"]:
        pass
    elif s["Damper"] == 0:
        out.append((0x43,))
    else:
        k = max(1, (s["Damper"] * 15 + 50) // 100)
        out.append((0x41, 0x0C, k, 0, k, 0, 0xFF))
    if sent and sent["Friction"] == s["Friction"]:
        pass
    elif s["Friction"] == 0:
        out.append((0x83,))
    else:
        f = s["Friction"] * 255 // 100
        out.append((0x81, 0x0E, f, f, f, 0, 0))
    return [bytes(c).ljust(7, b"\0") for c in out]


def parse_descriptor(data):
    """HID tanımından (ilk kullanım sayfası, ilk kullanım, numarasız çıkış raporunun bayt boyu)."""
    page = usage = None
    size = count = bits = 0
    numbered = False
    i = 0
    while i < len(data):
        prefix = data[i]
        if prefix == 0xFE:  # uzun öğe
            i += 3 + (data[i + 1] if i + 1 < len(data) else 0)
            continue
        n = (0, 1, 2, 4)[prefix & 3]
        value = int.from_bytes(data[i + 1:i + 1 + n], "little")
        tag = prefix & 0xFC
        if tag == 0x04 and page is None:
            page = value
        elif tag == 0x08 and usage is None:
            usage = value
        elif tag == 0x74:
            size = value
        elif tag == 0x94:
            count = value
        elif tag == 0x84:
            numbered = True
        elif tag == 0x90:
            bits += size * count
        i += 1 + n
    return page, usage, 0 if numbered else bits // 8


def parse_input(report):
    """(direksiyon -1..1, gaz, fren, debriyaj 0..1). Pedallar bırakıldığında 255 verir."""
    if len(report) < 9:
        return None
    x = report[4] | report[5] << 8
    return ((x - 32767.5) / 32767.5, 1 - report[6] / 255, 1 - report[7] / 255, 1 - report[8] / 255)


class Wheel:
    """Bağlantıyı izler ve son istenen ayarı tek bir arka plan iş parçacığından yazar."""

    def __init__(self, sysfs="/sys/class/hidraw", dev="/dev", product=0xC24F):
        self.sysfs, self.dev, self.product = sysfs, dev, product
        self.status, self.error, self.input = "disconnected", "", None
        self.fd = None
        self.out_len = 0
        self.lock = threading.Lock()
        self.desired = None
        self.sent = None
        self.dirty = self.keep = self.stopping = False
        self.last_send = 0.0
        self.resend_at = None
        self.wake_r, self.wake_w = os.pipe()
        os.set_blocking(self.wake_r, False)
        os.set_blocking(self.wake_w, False)
        self.thread = threading.Thread(target=self.loop, daemon=True)

    def start(self):
        self.thread.start()

    def wake(self):
        try:
            os.write(self.wake_w, b"x")
        except BlockingIOError:
            pass  # zaten uyanacak

    def apply(self, settings):
        with self.lock:
            self.desired, self.dirty = clamp(settings), True
        self.wake()

    def stop(self):
        self.stopping = True
        self.wake()
        if self.thread.is_alive():
            self.thread.join(1)

    @staticmethod
    def sleep_offset():
        # Bilgisayar uyuduğunda yalnızca BOOTTIME ilerler; aradaki fark artar.
        return time.clock_gettime(time.CLOCK_BOOTTIME) - time.clock_gettime(time.CLOCK_MONOTONIC)

    def loop(self):
        offset = self.sleep_offset()
        while True:
            # Turun başında oku: kapanış istenmişse son ayar gönderildikten sonra çıkılır.
            last = self.stopping
            try:
                if self.fd is None and not last:
                    self.connect()
                now_offset = self.sleep_offset()
                if now_offset - offset > 1 and self.fd is not None:
                    self.dirty = True
                    self.sent = None
                    self.resend_at = time.monotonic() + 8
                offset = now_offset
                if self.fd is not None:
                    self.send_if_due()
                if last:
                    break
                self.wait()
            except OSError as e:
                # Kablo çekilince buraya düşer; bir sonraki turda yeniden bağlanılır.
                self.disconnect()
                self.status, self.error = "error", e.strerror or str(e)
                if last:
                    break
                time.sleep(0.5)
        self.disconnect()

    def wait(self):
        fds = [self.wake_r] + ([self.fd] if self.fd is not None else [])
        ready, _, _ = select.select(fds, [], [], 0.25 if self.fd is not None else 1)
        if self.wake_r in ready:
            os.read(self.wake_r, 4096)
        if self.fd is not None and self.fd in ready:
            data = os.read(self.fd, 64)
            if not data:
                raise OSError("no data")
            self.input = parse_input(data) or self.input

    def send_if_due(self):
        now = time.monotonic()
        with self.lock:
            resend = self.resend_at is not None and now >= self.resend_at
            if self.desired is None or not (
                    self.dirty or resend or (self.keep and now - self.last_send >= 3)):
                return
            self.dirty = False
            settings = self.desired
        if resend:
            self.resend_at = self.sent = None
        for command in build_commands(settings, self.sent):
            # İlk bayt rapor numarası (0), ardından tam boy rapor.
            os.write(self.fd, b"\0" + command.ljust(self.out_len, b"\0"))
        self.sent = settings
        self.last_send = now
        time.sleep(0.03)  # kaydırıcı sürüklenirken direksiyonu komuta boğma

    def connect(self):
        status = "disconnected"
        for node in sorted(glob.glob(os.path.join(self.sysfs, "hidraw*"))):
            try:
                with open(os.path.join(node, "device", "uevent")) as f:
                    ids = [line.strip()[7:].split(":") for line in f if line.startswith("HID_ID=")]
                with open(os.path.join(node, "device", "report_descriptor"), "rb") as f:
                    page, usage, out_len = parse_descriptor(f.read())
            except OSError:
                continue  # aygıt tam bu sırada çıkarılmış
            if not ids or int(ids[0][1], 16) != 0x046D:
                continue
            product = int(ids[0][2], 16)
            if product == 0xC260:
                status = "ps4"
            if product != self.product or (page, usage) != (1, 4) or out_len < 7:
                continue
            try:
                fd = os.open(os.path.join(self.dev, os.path.basename(node)),
                             os.O_RDWR | os.O_CLOEXEC | os.O_NOCTTY)
            except PermissionError:
                status = "permission"
                continue
            self.fd, self.out_len = fd, out_len
            self.input = self.first_input(fd)
            with self.lock:
                self.dirty = True
            # Takılınca kendini kalibre ederken gelen komutu kaçırabilir; bitince bir kez daha gönder.
            self.resend_at = time.monotonic() + 8
            self.error = ""
            status = "connected"
            break
        self.status = status

    @staticmethod
    def first_input(fd):
        # G29 yalnızca bir şey değişince rapor yollar; ilk konumu ayrıca sor (Linux 5.11+).
        buf = bytearray(64)
        request = 3 << 30 | len(buf) << 16 | ord("H") << 8 | 0x0A  # HIDIOCGINPUT
        try:
            n = fcntl.ioctl(fd, request, buf, True)
        except OSError:
            return None
        return parse_input(buf[1:n])

    def disconnect(self):
        if self.fd is not None:
            os.close(self.fd)
        self.fd = self.input = self.resend_at = self.sent = None
        self.status = "disconnected"


def grant_access():
    """udev kuralını yönetici onayıyla kurar. Hata metni döner; None ise başarılı ya da vazgeçildi."""
    script = ('printf %s "$1" > "$2" && udevadm control --reload && '
              'udevadm trigger --action=add --subsystem-match=hidraw')
    try:
        r = subprocess.run(["pkexec", "/bin/sh", "-c", script, "sh", RULE, RULE_PATH],
                           stdout=subprocess.DEVNULL, stderr=subprocess.PIPE, universal_newlines=True)
    except FileNotFoundError:
        return "pkexec?\n\n" + RULE_PATH + ":\n" + RULE
    if r.returncode in (0, 126):  # 126: kullanıcı onay penceresini kapattı
        return None
    return r.stderr.strip() or str(r.returncode)


# ---------------------------------------------------------------- pencere
def load_gtk():
    import gi
    gi.require_version("Gtk", "3.0")
    from gi.repository import GLib, Gtk
    try:
        gi.require_foreign("cairo")
        can_draw = True
    except ImportError:
        can_draw = False  # çizim olmadan da çalışır
    return GLib, Gtk, can_draw


class MainWindow:
    SLIDERS = ("Spring", "Damper", "Friction", "Range")

    def __init__(self, gtk, app, wheel, store):
        self.GLib, self.Gtk, can_draw = gtk
        Gtk = self.Gtk
        self.wheel, self.store = wheel, store
        if store.language:
            Lang.current = store.language
        wheel.keep = store.keep
        self.loading = False
        self.labels = []
        self.angle = 0.0

        self.window = Gtk.Window(title=TITLE, resizable=False)
        if app is not None:
            self.window.set_application(app)
        self.window.set_icon_name("g29-wheel-settings")
        self.window.connect("delete-event", lambda *_: not self.resolve_unsaved())

        bar = Gtk.HeaderBar(title=TITLE, show_close_button=True)
        self.language = Gtk.ComboBoxText()
        self.language.append("tr", "Türkçe")
        self.language.append("en", "English")
        self.language.set_active_id(Lang.current)
        self.language.connect("changed", lambda c: self.change_language(c.get_active_id()))
        bar.pack_end(self.language)
        self.window.set_titlebar(bar)

        root = Gtk.Box(orientation=Gtk.Orientation.VERTICAL, spacing=18, margin=20)
        self.window.add(root)

        top = Gtk.Box(spacing=12)
        self.status = Gtk.Label(xalign=0, wrap=True, max_width_chars=70)
        self.allow = Gtk.Button(no_show_all=True)
        self.allow.connect("clicked", lambda *_: self.request_access())
        self.text(self.allow.set_label, "allow")
        top.pack_start(self.status, True, True, 0)
        top.pack_end(self.allow, False, False, 0)
        root.pack_start(top, False, False, 0)

        body = Gtk.Box(spacing=28)
        root.pack_start(body, True, True, 0)

        live = Gtk.Box(orientation=Gtk.Orientation.VERTICAL, spacing=6)
        live.set_size_request(200, -1)
        self.live = live
        self.drawing = None
        if can_draw:
            self.drawing = Gtk.DrawingArea()
            self.drawing.set_size_request(180, 180)
            self.drawing.connect("draw", self.draw_wheel)
            live.pack_start(self.drawing, False, False, 0)
        self.angle_label = Gtk.Label(margin_bottom=12)
        live.pack_start(self.angle_label, False, False, 0)
        self.pedals = []
        for key in ("throttle", "brake", "clutch"):
            label = Gtk.Label(xalign=0)
            self.text(label.set_text, key)
            level = Gtk.ProgressBar(margin_bottom=8)
            live.pack_start(label, False, False, 0)
            live.pack_start(level, False, False, 0)
            self.pedals.append(level)
        body.pack_start(live, False, False, 0)

        form = Gtk.Box(orientation=Gtk.Orientation.VERTICAL, spacing=4)
        body.pack_start(form, True, True, 0)

        row = Gtk.Box(spacing=8, margin_bottom=14)
        self.profile_box = Gtk.ComboBoxText()
        self.profile_box.connect("changed", lambda *_: self.profile_picked())
        row.pack_start(self.profile_box, True, True, 0)
        self.save_button = Gtk.Button()
        self.save_button.get_style_context().add_class("suggested-action")
        self.new_button = Gtk.Button()
        self.delete_button = Gtk.Button()
        for button, key, action in ((self.save_button, "save", self.save_current),
                                    (self.new_button, "save_as", self.save_as),
                                    (self.delete_button, "delete", self.delete_current)):
            self.text(button.set_label, key)
            button.connect("clicked", lambda _b, act=action: act())
            row.pack_start(button, False, False, 0)
        form.pack_start(row, False, False, 0)

        self.scales, self.values = {}, {}
        for key in self.SLIDERS:
            head = Gtk.Box()
            name, value = Gtk.Label(xalign=0), Gtk.Label(xalign=1)
            self.text(lambda t, w=name: w.set_markup("<b>" + t + "</b>"), key)
            head.pack_start(name, True, True, 0)
            head.pack_end(value, False, False, 0)
            form.pack_start(head, False, False, 0)
            form.pack_start(self.hint(key + "Hint"), False, False, 0)
            low, high, step = (40, 900, 10) if key == "Range" else (0, 100, 1)
            scale = Gtk.Scale.new_with_range(Gtk.Orientation.HORIZONTAL, low, high, step)
            scale.set_draw_value(False)
            scale.set_size_request(480, -1)
            scale.set_margin_bottom(10)
            scale.connect("value-changed", lambda *_: self.settings_changed())
            # Fare tekerleği yanlışlıkla sertliği değiştirmesin.
            scale.connect("scroll-event", lambda *_: True)
            form.pack_start(scale, False, False, 0)
            self.scales[key], self.values[key] = scale, value

        presets = Gtk.Box(spacing=8, margin_bottom=16)
        for degrees in (270, 360, 540, 900):
            button = Gtk.Button(label="{}°".format(degrees))
            button.connect("clicked", lambda _b, d=degrees: self.scales["Range"].set_value(d))
            presets.pack_start(button, False, False, 0)
        form.pack_start(presets, False, False, 0)

        self.keep = Gtk.CheckButton(active=store.keep)
        self.text(self.keep.set_label, "keep")
        self.keep.connect("toggled", lambda *_: self.keep_toggled())
        form.pack_start(self.keep, False, False, 0)
        form.pack_start(self.hint("keep_hint"), False, False, 0)

        self.show_profile(store.find(store.selected))
        self.refresh()
        self.timer = self.GLib.timeout_add(33, self.refresh)
        self.window.show_all()

    def text(self, setter, key):
        """Metni yazar ve dil değişince yenilenmesi için kaydeder."""
        self.labels.append((setter, key))
        setter(T(key))

    def hint(self, key):
        label = self.Gtk.Label(xalign=0, wrap=True, max_width_chars=70)
        label.get_style_context().add_class("dim-label")
        self.text(label.set_text, key)
        return label

    # ---- profiller
    def on_screen(self):
        return {k: int(round(self.scales[k].get_value())) for k in self.SLIDERS}

    def unsaved(self):
        return self.on_screen() != self.current["Settings"]

    def list_profiles(self):
        before, self.loading = self.loading, True
        self.profile_box.remove_all()
        for p in self.store.profiles:
            self.profile_box.append_text(p["Name"])
        self.select_current()
        self.loading = before

    def select_current(self):
        for i, p in enumerate(self.store.profiles):
            if p is self.current:
                self.profile_box.set_active(i)

    def show_profile(self, profile):
        self.loading = True
        self.current = profile
        self.store.selected = profile["Name"]
        self.list_profiles()
        for k in self.SLIDERS:
            self.scales[k].set_value(profile["Settings"][k])
        self.loading = False
        self.settings_changed()

    def settings_changed(self):
        if self.loading:
            return
        self.show_values()
        self.wheel.apply(self.on_screen())

    def show_values(self):
        for k, v in self.on_screen().items():
            self.values[k].set_text("{}°".format(v) if k == "Range" else T("percent", v) if v else T("off"))
        self.save_button.set_sensitive(self.unsaved())
        self.delete_button.set_sensitive(len(self.store.profiles) > 1)

    def profile_picked(self):
        i = self.profile_box.get_active()
        if self.loading or i < 0 or self.store.profiles[i] is self.current:
            return
        chosen = self.store.profiles[i]
        if not self.resolve_unsaved():
            self.loading = True
            self.select_current()
            self.loading = False
            return
        self.show_profile(chosen)
        self.persist()

    def resolve_unsaved(self):
        """Kaydedilmemiş değişiklik varsa sorar. Kullanıcı vazgeçerse False döner."""
        if not self.unsaved():
            return True
        answer = self.ask(T("ask_save", self.current["Name"]), T("save"), T("dont_save"), T("cancel"))
        return self.save_current() if answer == 0 else answer == 1

    def save_current(self):
        before = self.current["Settings"]
        self.current["Settings"] = self.on_screen()
        if not self.persist():
            self.current["Settings"] = before
            return False
        self.save_button.set_sensitive(False)
        return True

    def save_as(self):
        name = self.ask_name()
        if not name:
            return
        profile = self.store.find(name)
        if profile is None:
            profile = {"Name": name, "Settings": self.on_screen()}
            self.store.profiles.append(profile)
        elif self.ask(T("ask_overwrite", profile["Name"]), T("overwrite"), T("cancel")) == 0:
            profile["Settings"] = self.on_screen()
        else:
            return
        self.show_profile(profile)
        self.persist()

    def delete_current(self):
        if self.ask(T("ask_delete", self.current["Name"]), T("delete"), T("cancel")) != 0:
            return
        self.store.profiles = [p for p in self.store.profiles if p is not self.current]
        self.show_profile(self.store.profiles[0])
        self.persist()

    def persist(self):
        try:
            self.store.save()
            return True
        except OSError as e:
            self.ask(T("save_failed", e), T("close"))
            return False

    def keep_toggled(self):
        self.store.keep = self.wheel.keep = self.keep.get_active()
        self.persist()

    def change_language(self, language):
        if language == Lang.current:
            return
        Lang.current = self.store.language = language
        self.store.translate_defaults()
        for setter, key in self.labels:
            setter(T(key))
        self.list_profiles()
        self.show_values()
        self.refresh()
        self.persist()

    def request_access(self):
        self.allow.set_sensitive(False)

        def done(error):
            self.allow.set_sensitive(True)
            if error:
                self.ask(T("allow_failed", error), T("close"))
            self.wheel.wake()

        def work():
            error = grant_access()
            self.GLib.idle_add(done, error)
        threading.Thread(target=work, daemon=True).start()

    # ---- sorular
    def dialog(self, text, captions):
        Gtk = self.Gtk
        d = Gtk.MessageDialog(transient_for=self.window, modal=True, text=text,
                              message_type=Gtk.MessageType.OTHER, buttons=Gtk.ButtonsType.NONE)
        for i, caption in enumerate(captions):
            d.add_button(caption, i)
        d.set_default_response(0)
        return d

    def ask(self, text, *captions):
        """Basılan düğmenin sırasını, pencere kapatılırsa negatif bir sayı döner."""
        d = self.dialog(text, captions)
        answer = d.run()
        d.destroy()
        return answer

    def ask_name(self):
        d = self.dialog(T("new_name"), (T("save"), T("cancel")))
        entry = self.Gtk.Entry(max_length=40, activates_default=True)
        entry.connect("changed", lambda e: d.set_response_sensitive(0, bool(e.get_text().strip())))
        d.set_response_sensitive(0, False)
        d.get_message_area().pack_start(entry, False, False, 0)
        entry.show()
        answer = d.run()
        name = entry.get_text().strip()
        d.destroy()
        return name if answer == 0 else None

    # ---- canlı görünüm
    def refresh(self):
        status = self.wheel.status
        data = self.wheel.input if status == "connected" else None
        self.status.set_text(T(status, self.wheel.error) if status == "error" else T(status))
        self.allow.set_visible(status == "permission")
        self.live.set_opacity(1 if data else 0.5)
        steer, *pedals = data or (0, 0, 0, 0)
        self.angle = steer * self.scales["Range"].get_value() / 2
        self.angle_label.set_markup("<big><b>{}</b></big>".format(
            "{}°".format(int(round(self.angle))) if data else "–"))
        for level, value in zip(self.pedals, pedals):
            level.set_fraction(value)
        if self.drawing is not None:
            self.drawing.queue_draw()
        return True

    def draw_wheel(self, widget, cr):
        from math import pi, radians
        w, h = widget.get_allocated_width(), widget.get_allocated_height()
        c = widget.get_style_context().get_color(self.Gtk.StateFlags.NORMAL)
        cr.translate(w / 2, h / 2)
        cr.scale(min(w, h) / 100, min(w, h) / 100)
        cr.rotate(radians(self.angle))
        cr.set_source_rgb(c.red, c.green, c.blue)
        cr.set_line_width(8)
        cr.arc(0, 0, 41, 0, 2 * pi)
        cr.stroke()
        cr.set_line_width(7)
        for x1, y1, x2, y2 in ((-38, 0, -10, -4), (38, 0, 10, -4), (0, 10, 0, 38)):
            cr.move_to(x1, y1)
            cr.line_to(x2, y2)
            cr.stroke()
        cr.arc(0, 0, 15, 0, 2 * pi)
        cr.fill()
        cr.set_source_rgb(0.95, 0.64, 0.23)
        cr.rectangle(-3, -45.5, 6, 9)
        cr.fill()


def main():
    try:
        locale.setlocale(locale.LC_ALL, "")
    except locale.Error:
        pass
    try:
        gtk = load_gtk()
    except (ImportError, ValueError):
        message = ("GTK 3 for Python is missing / Python için GTK 3 eksik.\n"
                   "Ubuntu, Mint, Debian: sudo apt install python3-gi python3-gi-cairo gir1.2-gtk-3.0\n"
                   "Fedora: sudo dnf install python3-gobject gtk3\n"
                   "Arch: sudo pacman -S python-gobject python-cairo gtk3")
        print(message, file=sys.stderr)
        for tool in (["kdialog", "--error", message], ["zenity", "--error", "--text", message]):
            if shutil.which(tool[0]):
                subprocess.call(tool)
                break
        return 1

    Gtk = gtk[1]
    app = Gtk.Application(application_id=APP_ID)
    state = {}

    def activate(_app):
        # Uygulama zaten açıksa yeni pencere yerine eskisi öne gelir.
        if "view" not in state:
            state["wheel"] = Wheel()
            state["view"] = MainWindow(gtk, app, state["wheel"], Store(config_path()))
            state["wheel"].start()
        state["view"].window.present()

    app.connect("activate", activate)
    code = app.run(sys.argv[:1])
    if "wheel" in state:
        state["wheel"].stop()
    return code


if __name__ == "__main__":
    sys.exit(main())
