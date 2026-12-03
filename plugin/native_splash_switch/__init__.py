import base64
import ctypes
import os
import unicodedata
from ctypes import wintypes
from pathlib import Path

from krita import Extension, Krita
from PyQt5.QtCore import QIODevice, QSaveFile
from PyQt5.QtWidgets import QDialog, QLabel, QLineEdit, QMessageBox, QPushButton, QVBoxLayout


TITLE = "Заставка Krita"
MAX_CREDIT = 120


def assets_directory():
    config = Path(__file__).with_name("assets-path.txt")
    try:
        value = config.read_text(encoding="utf-8-sig").strip()
    except FileNotFoundError:
        return config.parent / "assets"
    directory = Path(value)
    if not directory.is_absolute():
        raise ValueError(f"В {config.name} нужен абсолютный путь к папке заставки.")
    return directory


def save_credit(path, text):
    if len(text.encode("utf-16-le")) // 2 > MAX_CREDIT or any(
        unicodedata.category(char) in ("Cc", "Zl", "Zp") for char in text
    ):
        raise ValueError("Подпись должна быть одной строкой до 120 символов.")
    content = text.encode("utf-8")
    file = QSaveFile(os.fspath(path))
    if not file.open(QIODevice.WriteOnly) or file.write(content) != len(content) or not file.commit():
        raise OSError(file.errorString())
    return "b64:" + base64.b64encode(content).decode("ascii")


def start_switch(parent, operation, credit):
    if os.name != "nt":
        raise OSError("Переключатель заставки поддерживает Windows x64.")
    directory = assets_directory()
    executable = directory / "Krita Splash Switch.exe"
    if not executable.is_file():
        raise FileNotFoundError(f"Не найдена утилита замены заставки:\n{executable}")

    shell_execute = ctypes.windll.shell32.ShellExecuteW
    shell_execute.argtypes = (
        wintypes.HWND, wintypes.LPCWSTR, wintypes.LPCWSTR,
        wintypes.LPCWSTR, wintypes.LPCWSTR, ctypes.c_int,
    )
    shell_execute.restype = ctypes.c_ssize_t
    argument = operation
    if operation == "--apply":
        argument += " " + save_credit(directory / "splash-credit.txt", credit)
    result = shell_execute(
        int(parent.winId()), "runas", os.fspath(executable), argument,
        os.path.join(os.environ.get("SystemRoot", r"C:\Windows"), "System32"), 1,
    )
    if result == 5:
        raise OSError("Windows не запустила утилиту. Подтверди запрос прав администратора.")
    if result <= 32:
        raise OSError(f"Windows не запустила утилиту (код {result}). Изменение не запланировано.")


class SplashDialog(QDialog):
    def __init__(self, parent):
        super().__init__(parent)
        self.setWindowTitle(TITLE)

        instructions = QLabel(
            "Экспортируй фон в splash.png и нажми «Обновить заставку». "
            "После подтверждения Windows сохрани работу и закрой Krita. "
            "Окно ожидания покажет оставшиеся процессы Krita. "
            "Открой программу снова после сообщения об окончании."
        )
        instructions.setWordWrap(True)
        signature = QLabel(
            "Замена фона или подписи аннулирует цифровую подпись изменённых DLL. "
            "Откат возвращает оригиналы."
        )
        signature.setWordWrap(True)

        self.credit = QLineEdit(self)
        self.credit.setMaxLength(MAX_CREDIT)
        self.credit.setPlaceholderText("Пустое поле оставляет штатную подпись")
        credit_label = QLabel("Подпись автора")
        credit_label.setBuddy(self.credit)
        try:
            path = assets_directory() / "splash-credit.txt"
            if path.exists() and path.stat().st_size <= 1024:
                self.credit.setText(path.read_text(encoding="utf-8"))
        except (OSError, ValueError):
            pass

        apply = QPushButton("Обновить заставку")
        apply.clicked.connect(lambda: self.queue_change("--apply"))
        restore = QPushButton("Вернуть штатную")
        restore.clicked.connect(lambda: self.queue_change("--restore"))
        close = QPushButton("Закрыть")
        close.clicked.connect(self.reject)
        close.setDefault(True)

        layout = QVBoxLayout(self)
        layout.addWidget(instructions)
        layout.addWidget(credit_label)
        layout.addWidget(self.credit)
        layout.addWidget(signature)
        layout.addWidget(apply)
        layout.addWidget(restore)
        layout.addWidget(close)
        self.resize(420, self.sizeHint().height())

    def queue_change(self, operation):
        try:
            start_switch(self, operation, self.credit.text())
        except (OSError, ValueError) as error:
            QMessageBox.warning(self, TITLE, str(error))
            return
        self.accept()


class NativeSplashSwitch(Extension):
    def setup(self):
        pass

    def createActions(self, window):
        action = window.createAction(
            "native_splash_switch", "Заставка Krita…", "tools/scripts"
        )
        action.triggered.connect(self.show_switcher)

    def show_switcher(self):
        parent = Krita.instance().activeWindow().qwindow()
        SplashDialog(parent).exec_()


app = Krita.instance()
app.addExtension(NativeSplashSwitch(app))
