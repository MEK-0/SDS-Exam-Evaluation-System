# Kurgusal PDF ve DOCX soru kâğıdı fixture'larını üretir: python uret.py <DejaVuSans.ttf> <çıktı klasörü>
import io
import sys

from docx import Document
from docx.oxml import parse_xml
from docx.shared import Cm
from PIL import Image
from reportlab.lib.pagesizes import A4
from reportlab.lib.utils import ImageReader
from reportlab.pdfbase import pdfmetrics
from reportlab.pdfbase.ttfonts import TTFont
from reportlab.pdfgen import canvas

MATH = 'xmlns:m="http://schemas.openxmlformats.org/officeDocument/2006/math"'

PAGE_ONE = [
    "Kurgu Üniversitesi Örnek Ders Ara Sınavı",
    "Açıklama: Her sorunun tek doğru şıkkı vardır.",
    "",
    "1) Aşağıdakilerden hangisi bir sıralama algoritmasıdır? (10 puan)",
    "A) Hızlı sıralama",
    "B) İkili arama",
    "C) Yığın",
    "D) Kuyruk",
    "Cevap: A",
    "",
    "2) Aşağıdaki sözcüklerden hangisi büyük İ harfiyle başlar? (15 puan)",
    "A) ışık",
    "B) şüphe",
    "C) İĞNE",
    "D) çığ",
    "E) öğüt",
    "",
    "3) Bir baytta kaç bit vardır? (10 puan)",
    "A) Dört   B) Sekiz   C) On   D) On altı",
    "",
    "4) Şıklarından biri eksik olan bozuk soru hangisidir? (10 puan)",
    "A) Birinci",
    "B) İkinci",
    "D) Dördüncü",
    "",
    "6) Cevabı iki yerde farklı yazılmış soru hangisidir? (10 puan)",
    "A) Elma",
    "B) Armut",
    "C) Çilek",
    "D) Üzüm",
    "Cevap: A",
    "",
    "7) Cevap anahtarında okunamayan ve metni",
    "iki satıra bölünen soru hangisidir?",
    "A) Göl",
    "B) Irmak",
    "C) Deniz",
    "D) Okyanus",
]

PAGE_THREE = [
    "CEVAP ANAHTARI",
    "1-A   2-C   3-B",
    "4-D   6-C   7-?",
]


def image_bytes():
    buffer = io.BytesIO()
    Image.new("RGB", (60, 40), (30, 90, 160)).save(buffer, format="PNG")
    buffer.seek(0)
    return buffer


def draw_lines(page, lines):
    page.setFont("Kurgu", 11)
    top = A4[1] - 60
    for line in lines:
        if line:
            page.drawString(60, top, line)
        top -= 17


def build_pdf(path, font_path):
    pdfmetrics.registerFont(TTFont("Kurgu", font_path))
    page = canvas.Canvas(path, pagesize=A4, invariant=1)
    page.setTitle("Kurgusal soru kâğıdı")
    page.setAuthor("Kurgu")
    draw_lines(page, PAGE_ONE)
    page.showPage()
    page.drawImage(ImageReader(image_bytes()), 100, 500, 240, 160)
    page.showPage()
    draw_lines(page, PAGE_THREE)
    page.showPage()
    page.save()


def add_equation(paragraph, text):
    paragraph._p.append(parse_xml(f"<m:oMath {MATH}><m:r><m:t>{text}</m:t></m:r></m:oMath>"))


def build_docx(path):
    document = Document()
    document.core_properties.author = "Kurgu"
    document.core_properties.last_modified_by = "Kurgu"
    add = document.add_paragraph
    add("Kurgu Üniversitesi Örnek Ders Final Sınavı")
    add("1. Aşağıdakilerden hangisi bir işletim sistemidir? (20 puan)")
    add("A. Çekirdek")
    add("B. Linux")
    add("C. Derleyici")
    add("D. Tarayıcı")
    add("Doğru Cevap: B")
    add("2. Aşağıdaki ifadelerden hangisi doğrudur? (20 puan)")
    add_equation(add("A. "), "x=√2")
    add("B. İki çift sayıdır.")
    add("C. Üç çift sayıdır.")
    add("D. Beş çift sayıdır.")
    add("3. Şekildeki yapı hangisidir? (20 puan)")
    document.add_picture(image_bytes(), width=Cm(3))
    add("A. Ağaç")
    add("B. Çizge")
    add("C. Öbek")
    add("D. Dizi")
    add("4. Şıkları otomatik numaralandırılmış soru hangisidir? (20 puan)")
    for choice in ["Yığın", "Kuyruk", "Liste", "Küme"]:
        document.add_paragraph(choice, style="List Number")
    add("5. Yığın veri yapısının çalışma ilkesini açıklayınız. (20 puan)")
    add("Cevap Anahtarı")
    table = document.add_table(rows=1, cols=3)
    for index, entry in enumerate(["1) B", "2) A", "3) C"]):
        table.rows[0].cells[index].text = entry
    document.save(path)


def build_encrypted_pdf(path, font_path):
    pdfmetrics.registerFont(TTFont("Kurgu", font_path))
    page = canvas.Canvas(path, pagesize=A4, encrypt="kurgu-parola", invariant=1)
    draw_lines(page, PAGE_ONE[:9])
    page.showPage()
    page.save()


if __name__ == "__main__":
    build_pdf(sys.argv[2] + "/soru-kagidi.pdf", sys.argv[1])
    build_docx(sys.argv[2] + "/soru-kagidi.docx")
    build_encrypted_pdf(sys.argv[2] + "/soru-parolali.pdf", sys.argv[1])
