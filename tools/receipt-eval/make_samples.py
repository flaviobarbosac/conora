"""Builds synthetic Brazilian receipts (fictitious data) to measure the receipt reader.

Usage: python tools/receipt-eval/make_samples.py [output_dir]
Writes the images and an expected.json with the ground truth of every sample.
"""
import io
import json
import random
import sys
from pathlib import Path

from PIL import Image, ImageDraw, ImageFilter, ImageFont

OUT = Path(sys.argv[1] if len(sys.argv) > 1 else "artifacts/receipt-eval")
FONTS = Path("C:/Windows/Fonts")
random.seed(20261204)


def font(name, size):
    return ImageFont.truetype(str(FONTS / name), size)


def cnpj(base12):
    def dv(digits, weights):
        rest = sum(int(d) * w for d, w in zip(digits, weights)) % 11
        return "0" if rest < 2 else str(11 - rest)

    d1 = dv(base12, [5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2])
    d2 = dv(base12 + d1, [6, 5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2])
    return base12 + d1 + d2


def fmt_cnpj(c):
    return f"{c[:2]}.{c[2:5]}.{c[5:8]}/{c[8:12]}-{c[12:]}"


def money(value):
    whole, cents = f"{value:.2f}".split(".")
    groups = []
    while whole:
        groups.insert(0, whole[-3:])
        whole = whole[:-3]
    return ".".join(groups) + "," + cents


def bank_line(amount):
    cents = f"{int(round(amount * 100)):010d}"
    return f"34191.79001 01043.510047 91020.150008 7 1234{cents}"


def utility_line(amount):
    cents = f"{int(round(amount * 100)):011d}"
    digits = "836" + "0" + cents + "0051" + "20261212" + "0001234567890123456789"
    digits = digits[:48].ljust(48, "0")
    return " ".join(digits[i:i + 12] for i in range(0, 48, 12))


def access_key(issuer):
    raw = "32" + "2611" + issuer + "65" + "001" + "000482913" + "1" + "58274619" + "3"
    return " ".join(raw[i:i + 4] for i in range(0, 44, 4))


def paper(lines, width=560, mono=True, pad=28, bg=(252, 251, 246)):
    """lines: list of (text, style) where style in {'', 'b', 'c', 'bc', 'big', 'small', 'hr'}."""
    regular = "consola.ttf" if mono else "arial.ttf"
    bold = "consolab.ttf" if mono else "arialbd.ttf"
    sizes = {"": 19, "b": 19, "c": 19, "bc": 21, "big": 30, "small": 15, "hr": 19}
    height = pad * 2 + sum(int(sizes[s] * 1.45) for _, s in lines)
    img = Image.new("RGB", (width, height), bg)
    draw = ImageDraw.Draw(img)
    y = pad
    for text, style in lines:
        size = sizes[style]
        f = font(bold if style in ("b", "bc", "big") else regular, size)
        if style == "hr":
            draw.line((pad, y + size // 2, width - pad, y + size // 2), fill=(60, 60, 60), width=1)
        else:
            x = pad
            if style in ("c", "bc", "big"):
                x = (width - draw.textlength(text, font=f)) / 2
            draw.text((x, y), text, font=f, fill=(25, 25, 25))
        y += int(size * 1.45)
    return img


def two(left, right, width=44):
    gap = max(1, width - len(left) - len(right))
    return left + " " * gap + right


def as_photo(doc, tilt=4.0, blur=1.1, noise=14, dark=False, scale=2.4):
    """Places the paper on a table, with tilt, soft focus, uneven light and sensor noise."""
    doc = doc.resize((int(doc.width * scale), int(doc.height * scale)), Image.LANCZOS)
    rotated = doc.convert("RGBA").rotate(tilt, expand=True, resample=Image.BICUBIC)
    margin = 260
    table = Image.new("RGB", (rotated.width + margin * 2, rotated.height + margin * 2), (92, 70, 52))
    grain = Image.effect_noise(table.size, 22).convert("RGB")
    table = Image.blend(table, grain, 0.18)
    table.paste(rotated, (margin, margin), rotated)
    w, h = table.size
    quad = (0, 0, int(w * 0.035), h, int(w * 0.985), int(h * 0.99), w, int(h * 0.02))
    table = table.transform((w, h), Image.QUAD, quad, resample=Image.BICUBIC)
    shade = Image.linear_gradient("L").resize((w, h)).rotate(35)
    low, high = (0.42, 0.78) if dark else (0.72, 1.0)
    shade = shade.point(lambda v: int(255 * (low + (high - low) * v / 255)))
    table = Image.composite(table, Image.new("RGB", (w, h), (0, 0, 0)), shade)
    table = table.filter(ImageFilter.GaussianBlur(blur))
    speckle = Image.effect_noise((w, h), noise).convert("RGB")
    return Image.blend(table, speckle, 0.10)


def save(img, name, quality=82, exif_orientation=None):
    OUT.mkdir(parents=True, exist_ok=True)
    path = OUT / name
    if name.endswith(".png"):
        img.save(path)
        return
    kwargs = {"quality": quality}
    if exif_orientation:
        exif = Image.Exif()
        exif[0x0112] = exif_orientation
        kwargs["exif"] = exif
    img.convert("RGB").save(path, "JPEG", **kwargs)


# --- documents -------------------------------------------------------------

MERCADO = cnpj("274195630001")
PADARIA = cnpj("081637420001")
OFICINA = cnpj("459021780001")
CONDOMINIO = cnpj("316408950001")
ESCOLA = cnpj("502973160001")
CLINICA = cnpj("193850270001")
TOMADOR = cnpj("640182390001")
POSTO = cnpj("078264910002")
RESTAURANTE = cnpj("385710460001")
FARMACIA = cnpj("612049380015")
ENERGIA = cnpj("284039170001")


def doc_mercado():
    items = [
        ("ARROZ BRANCO T1 5KG", 28.90), ("FEIJAO CARIOCA 1KG", 8.49), ("OLEO DE SOJA 900ML", 7.29),
        ("LEITE INTEGRAL 1L", 5.19), ("CAFE TORRADO 500G", 21.90), ("ACUCAR CRISTAL 5KG", 19.98),
        ("MACARRAO ESPAGUETE", 4.59), ("MOLHO DE TOMATE", 3.29), ("FARINHA DE TRIGO 1KG", 5.89),
        ("SABAO EM PO 1,6KG", 24.90), ("DETERGENTE 500ML", 2.79), ("PAPEL HIGIENICO 12UN", 22.90),
        ("AMACIANTE 2L", 13.49), ("FRANGO CONGELADO KG", 31.76), ("CARNE MOIDA KG", 38.42),
        ("LINGUICA TOSCANA KG", 19.85), ("QUEIJO MUSSARELA KG", 27.33), ("PRESUNTO FATIADO", 12.47),
        ("PAO DE FORMA", 8.99), ("MARGARINA 500G", 7.89), ("IOGURTE NATURAL", 6.45),
        ("BANANA PRATA KG", 9.12), ("MACA GALA KG", 11.38), ("TOMATE KG", 8.77),
        ("CEBOLA KG", 4.96), ("BATATA INGLESA KG", 7.41), ("ALFACE UN", 3.49),
        ("REFRIGERANTE 2L", 9.99), ("SUCO DE UVA 1L", 14.90), ("AGUA MINERAL 5L", 8.90),
        ("BISCOITO RECHEADO", 3.19), ("CHOCOLATE BARRA", 6.99), ("ACHOCOLATADO 400G", 9.79),
        ("CREME DENTAL", 5.49), ("SABONETE 6UN", 11.94), ("SHAMPOO 350ML", 16.90),
    ]
    subtotal = round(sum(v for _, v in items), 2)
    discount = 12.40
    total = round(subtotal - discount, 2)
    lines = [
        ("SUPERMERCADO BOA PRACA LTDA", "bc"), ("Av. das Castanheiras, 1820 - Centro", "c"),
        ("Vila Velha - ES", "c"), (f"CNPJ: {fmt_cnpj(MERCADO)}  IE: 082.417.36-5", "c"), ("", "hr"),
        ("DOCUMENTO AUXILIAR DA NOTA FISCAL", "c"), ("DE CONSUMIDOR ELETRONICA", "c"), ("", "hr"),
        ("#  DESCRICAO              QTD   VL TOTAL", ""),
    ]
    for i, (name, value) in enumerate(items, 1):
        lines.append((two(f"{i:03d} {name}", money(value)), ""))
    lines += [
        ("", "hr"), (two("QTD. TOTAL DE ITENS", str(len(items))), ""),
        (two("VALOR TOTAL R$", money(subtotal)), ""), (two("DESCONTOS R$", money(discount)), ""),
        (two("VALOR A PAGAR R$", money(total)), "b"), (two("FORMA DE PAGAMENTO", "VALOR PAGO R$"), ""),
        (two("Cartao de Credito", money(total)), ""), ("", "hr"),
        ("Consulte pela Chave de Acesso em", "c"), ("www.sefaz.es.gov.br/nfce/consulta", "c"),
        (access_key(MERCADO)[:27], "c"), (access_key(MERCADO)[28:], "c"), ("", "hr"),
        ("CONSUMIDOR - CPF 418.672.930-15", "c"),
        ("NFC-e n. 000482913 Serie 001 28/11/2026 19:42:10", "small"),
        ("Protocolo de autorizacao: 332260094817263", "small"),
        ("Data de autorizacao: 28/11/2026 19:42:14", "small"),
        ("Tributos Totais Incidentes (Lei 12.741/2012) R$ 61,84", "small"),
    ]
    truth = dict(names=["SUPERMERCADO BOA PRACA"], cnpj=MERCADO, amount=total, date="2026-11-28", paid=True)
    return paper(lines), truth


def doc_slip():
    lines = [
        ("PADARIA PAO DOURADO", "bc"), (f"CNPJ: {fmt_cnpj(PADARIA)}", "c"),
        ("R. SETE DE SETEMBRO 45 VITORIA ES", "small"), ("", "hr"), ("VIA CLIENTE", "c"),
        ("MASTERCARD CREDITO A VISTA", ""), ("************4821", ""), (two("28/11/26", "07:41:33"), ""),
        (two("TERM: 61402987", "DOC: 004917"), ""), (two("AUT: 073915", "NSU: 000184726"), ""),
        ("VALOR: R$ 23,90", "big"), ("", "hr"), ("TRANSACAO AUTORIZADA MEDIANTE", "small"),
        ("USO DE SENHA PESSOAL", "small"),
    ]
    truth = dict(names=["PADARIA PAO DOURADO"], cnpj=PADARIA, amount=23.90, date="2026-11-28", paid=True)
    return paper(lines, width=430), truth


def doc_pix_empresa():
    lines = [
        ("Comprovante de transferencia", "bc"), ("Pix", "c"), ("", "hr"), ("Valor", "small"),
        ("R$ 1.250,00", "big"), ("Data do pagamento", "small"), ("02/12/2026 - 14:03:22", ""),
        ("Tipo de transferencia", "small"), ("Pix", ""), ("", "hr"), ("Destino", "b"), ("Nome", "small"),
        ("OFICINA MECANICA IRMAOS PRADO LTDA", ""), ("CNPJ", "small"), (fmt_cnpj(OFICINA), ""),
        ("Instituicao", "small"), ("BANCO COOPERATIVO DO VALE S.A.", ""), ("", "hr"), ("Origem", "b"),
        ("Nome", "small"), ("Helena Marques Dutra", ""), ("CPF", "small"), ("***.482.917-**", ""),
        ("Instituicao", "small"), ("BANCO DIGITAL AURORA S.A.", ""), ("", "hr"),
        ("ID da transacao", "small"), ("E60746948202612021703a1b2c3d4e5f6", "small"),
    ]
    truth = dict(names=["OFICINA MECANICA IRMAOS PRADO"], cnpj=OFICINA, amount=1250.00, date="2026-12-02",
                 paid=True)
    return paper(lines, width=540, mono=False, bg=(255, 255, 255)), truth


def doc_pix_pessoa():
    lines = [
        ("Pix enviado", "bc"), ("R$ 180,00", "big"), ("3 dez 2026, 09:15", "c"), ("", "hr"),
        ("Para", "b"), ("Marlene Aparecida Tavares", ""), ("CPF ***.305.118-**", ""),
        ("Banco Popular do Sul", ""), ("Chave Pix: (27) 9****-4410", ""), ("", "hr"), ("De", "b"),
        ("Helena Marques Dutra", ""), ("Banco Digital Aurora", ""), ("", "hr"),
        ("Descricao: diarista novembro", ""), ("Autenticacao", "small"),
        ("7F3A91C2D45E8B06A17C", "small"),
    ]
    truth = dict(names=["MARLENE APARECIDA TAVARES"], cnpj=None, amount=180.00, date="2026-12-03", paid=True)
    return paper(lines, width=500, mono=False, bg=(255, 255, 255)), truth


def doc_boleto_pago():
    lines = [
        ("Comprovante de pagamento de boleto", "bc"), ("", "hr"), ("Beneficiario", "small"),
        ("CONDOMINIO EDIFICIO SOLAR DAS PALMEIRAS", ""), (f"CNPJ {fmt_cnpj(CONDOMINIO)}", ""),
        ("Pagador", "small"), ("Helena Marques Dutra", ""), ("CPF ***.482.917-**", ""), ("", "hr"),
        (two("Data de vencimento", "10/12/2026", 40), ""), (two("Data do pagamento", "01/12/2026", 40), ""),
        (two("Valor do documento", "R$ 850,00", 40), ""), (two("Juros e multa", "R$ 0,00", 40), ""),
        (two("Valor pago", "R$ 850,00", 40), "b"), ("", "hr"), ("Linha digitavel", "small"),
        (bank_line(850.00), "small"), ("Autenticacao bancaria", "small"),
        ("A4.19.C7.2E.80.5D.F1.36", "small"),
    ]
    truth = dict(names=["CONDOMINIO EDIFICIO SOLAR DAS PALMEIRAS"], cnpj=CONDOMINIO, amount=850.00,
                 date="2026-12-01", paid=True)
    return paper(lines, width=620, bg=(255, 255, 255)), truth


def doc_boleto():
    lines = [
        ("BANCO COOPERATIVO DO VALE  | 341-7 |", "b"), (bank_line(1320.50), "b"), ("", "hr"),
        ("Local de pagamento: pagavel em qualquer banco ate o vencimento", "small"),
        (two("Beneficiario", "Vencimento", 52), "small"),
        (two("ESCOLA CAMINHO DO SABER LTDA", "15/12/2026", 52), "b"),
        (f"CNPJ {fmt_cnpj(ESCOLA)}", ""), (two("Data do documento", "Valor do documento", 52), "small"),
        (two("01/12/2026", "R$ 1.320,50", 52), "b"),
        ("Instrucoes: apos o vencimento cobrar multa de 2% e juros de 1% a.m.", "small"),
        ("Mensalidade escolar dezembro/2026 - aluno 20418", "small"), ("", "hr"), ("Pagador", "small"),
        ("Helena Marques Dutra - CPF 271.482.917-60", ""), ("Rua das Acacias, 77 - Vitoria ES", ""),
        ("", "hr"), ("||| || ||| | || |||| | ||| || | ||| |||| || | ||| || ||||", "c"),
    ]
    truth = dict(names=["ESCOLA CAMINHO DO SABER"], cnpj=ESCOLA, amount=1320.50, date="2026-12-15",
                 paid=False)
    return paper(lines, width=720, bg=(255, 255, 255)), truth


def doc_nfse():
    lines = [
        ("PREFEITURA MUNICIPAL DE VITORIA", "bc"), ("NOTA FISCAL DE SERVICOS ELETRONICA - NFS-e", "c"),
        (two("Numero da nota: 00003817", "Emissao: 25/11/2026 10:12", 58), ""), ("", "hr"),
        ("PRESTADOR DE SERVICOS", "b"), ("CLINICA ODONTOLOGICA SORRISO PLENO LTDA", ""),
        (f"CNPJ: {fmt_cnpj(CLINICA)}   Inscricao municipal: 1184027", ""), ("", "hr"),
        ("TOMADOR DE SERVICOS", "b"), ("ATELIE DUTRA CONFECCOES LTDA", ""),
        (f"CNPJ: {fmt_cnpj(TOMADOR)}", ""), ("", "hr"), ("DISCRIMINACAO DOS SERVICOS", "b"),
        ("Tratamento odontologico - restauracao e limpeza", ""), ("", "hr"),
        (two("Valor dos servicos", "R$ 600,00", 58), ""), (two("Deducoes", "R$ 0,00", 58), ""),
        (two("ISS (5%)", "R$ 30,00", 58), ""), (two("VALOR TOTAL DA NOTA", "R$ 600,00", 58), "b"),
        ("Codigo de verificacao: K7QF-M2ZD", "small"),
    ]
    truth = dict(names=["CLINICA ODONTOLOGICA SORRISO PLENO"], cnpj=CLINICA, amount=600.00,
                 date="2026-11-25", paid=True)
    return paper(lines, width=780, bg=(255, 255, 255)), truth


def doc_posto():
    lines = [
        ("AUTO POSTO ESTRADA REAL LTDA", "bc"), ("ROD. DO SOL KM 12 - GUARAPARI ES", "c"),
        (f"CNPJ {fmt_cnpj(POSTO)} IE 083.920.14-7", "c"), ("", "hr"), ("Extrato No. 048213", "c"),
        ("CUPOM FISCAL ELETRONICO - SAT", "c"), ("", "hr"), ("#|COD|DESC|QTD|UN|VL UN R$|VL ITEM R$", "small"),
        ("001 GASOLINA COMUM", ""), (two("   35,653 L X 5,890", "210,00"), ""), ("", "hr"),
        (two("TOTAL R$", "210,00"), "b"), (two("Dinheiro", "250,00"), ""), (two("Troco R$", "40,00"), ""),
        ("", "hr"), ("SAT No. 900.014.827", "c"), ("30/11/2026 - 18:22:47", "c"),
        ("3526 1107 8264 9100 0259 5900 0148 2704 8213 6190 7735", "small"),
        ("Bomba 04 Bico 11  Placa: ---", "small"),
    ]
    truth = dict(names=["AUTO POSTO ESTRADA REAL"], cnpj=POSTO, amount=210.00, date="2026-11-30", paid=True)
    return paper(lines, width=520), truth


def doc_restaurante():
    lines = [
        ("CANTINA NONNA GIULIA", "bc"), ("Restaurante Giulia & Filhos Ltda", "c"),
        (f"CNPJ {fmt_cnpj(RESTAURANTE)}", "c"), ("", "hr"), ("MESA 14      29/11/2026 21:37", ""),
        ("Atendente: Rafael", ""), ("", "hr"), (two("2 LASANHA BOLONHESA", "78,00"), ""),
        (two("1 SALADA CAPRESE", "29,00"), ""), (two("2 SUCO NATURAL", "19,00"), ""),
        (two("1 TIRAMISU", "16,00"), ""), ("", "hr"), (two("SUBTOTAL", "142,00"), ""),
        (two("SERVICO 10%", "14,20"), ""), (two("TOTAL", "156,20"), "b"), ("", "hr"),
        (two("PAGO - PIX", "156,20"), ""), ("Obrigado pela preferencia!", "c"),
    ]
    truth = dict(names=["CANTINA NONNA GIULIA", "RESTAURANTE GIULIA & FILHOS"], cnpj=RESTAURANTE,
                 amount=156.20, date="2026-11-29", paid=True)
    return paper(lines, width=520), truth


def doc_farmacia():
    lines = [
        ("DROGARIA VIDA LEVE", "bc"), ("Farmacias Vida Leve S.A. - Filial 15", "c"),
        (f"CNPJ: {fmt_cnpj(FARMACIA)}", "c"), ("", "hr"), ("DANFE NFC-e", "c"), ("", "hr"),
        (two("DIPIRONA 500MG 10CP", "9,90"), ""), (two("PROTETOR SOLAR FPS50", "64,90"), ""),
        (two("VITAMINA C 1G 10CP", "22,00"), ""), ("", "hr"), (two("TOTAL R$", "96,80"), ""),
        (two("DESCONTO CONVENIO R$", "-19,36"), ""), (two("TOTAL A PAGAR R$", "77,44"), "b"),
        (two("Cartao de Debito", "77,44"), ""), ("", "hr"), ("CPF do consumidor: 271.482.917-60", ""),
        ("Emissao: 01/12/2026 12:05:51", ""), ("Chave de acesso", "small"),
        (access_key(FARMACIA)[:27], "small"), (access_key(FARMACIA)[28:], "small"),
        ("Voce economizou R$ 19,36", "c"),
    ]
    truth = dict(names=["DROGARIA VIDA LEVE", "FARMACIAS VIDA LEVE"], cnpj=FARMACIA, amount=77.44,
                 date="2026-12-01", paid=True)
    return paper(lines, width=520), truth


def doc_recibo():
    lines = [
        ("RECIBO", "big"), (two("No. 0457", "R$ 350,00", 40), "b"), ("", "hr"),
        ("Recebi de Helena Marques Dutra a importancia de", ""),
        ("trezentos e cinquenta reais, referente a servico", ""),
        ("de jardinagem e poda realizado no mes de novembro.", ""), ("", ""),
        ("Vitoria, 27 de novembro de 2026.", ""), ("", ""), ("______________________________", "c"),
        ("Jardinagem Verde Vivo", "c"), ("Antonio Carlos Ribeiro", "c"),
    ]
    truth = dict(names=["JARDINAGEM VERDE VIVO", "ANTONIO CARLOS RIBEIRO"], cnpj=None, amount=350.00,
                 date="2026-11-27", paid=True)
    return paper(lines, width=640, mono=False, bg=(250, 248, 240)), truth


def doc_energia():
    lines = [
        ("LUZ DO LITORAL DISTRIBUIDORA DE ENERGIA S.A.", "b"), (f"CNPJ {fmt_cnpj(ENERGIA)}", ""),
        ("Nota Fiscal / Conta de Energia Eletrica", ""), ("", "hr"),
        (two("Cliente: Helena Marques Dutra", "Instalacao: 0048271935", 62), ""),
        (two("Referencia: 11/2026", "Emissao: 28/11/2026", 62), ""),
        (two("Leitura atual: 24/11/2026", "Consumo: 318 kWh", 62), ""), ("", "hr"),
        (two("Energia eletrica", "268,90", 62), ""), (two("Contribuicao iluminacao publica", "31,22", 62), ""),
        (two("Bandeira tarifaria", "12,35", 62), ""), ("", "hr"),
        (two("VENCIMENTO  12/12/2026", "TOTAL A PAGAR  R$ 312,47", 62), "b"), ("", "hr"),
        (utility_line(312.47), "small"), ("||| | || ||| |||| | || ||| | |||| || | ||| || ||| | ||||", "c"),
    ]
    truth = dict(names=["LUZ DO LITORAL"], cnpj=ENERGIA, amount=312.47, date="2026-12-12", paid=False)
    return paper(lines, width=820, bg=(255, 255, 255)), truth


def main():
    expected = {}

    def add(name, img, truth, **kwargs):
        save(img, name, **kwargs)
        expected[name] = truth

    mercado, t = doc_mercado()
    add("mercado-nfce-limpo.png", mercado, t)
    add("mercado-nfce-foto.jpg", as_photo(mercado, tilt=3.0, scale=2.2), t, quality=78)
    add("mercado-nfce-deitado.jpg", as_photo(mercado, tilt=-2.0, scale=2.2).rotate(90, expand=True), t,
        quality=78)

    slip, t = doc_slip()
    add("maquininha-limpo.png", slip, t)
    add("maquininha-foto.jpg", as_photo(slip, tilt=-7.0, blur=1.6, scale=3.0), t, quality=70)
    # Pixels are stored sideways; only the EXIF tag says how to show them (what phone cameras do).
    add("maquininha-exif.jpg", as_photo(slip, tilt=2.0, scale=3.0).rotate(90, expand=True), t,
        exif_orientation=6)

    pix, t = doc_pix_empresa()
    add("pix-empresa-print.png", pix.resize((pix.width * 2, pix.height * 2), Image.LANCZOS), t)
    pix2, t = doc_pix_pessoa()
    add("pix-pessoa-print.png", pix2.resize((pix2.width * 2, pix2.height * 2), Image.LANCZOS), t)

    pago, t = doc_boleto_pago()
    add("boleto-pago-print.png", pago.resize((pago.width * 2, pago.height * 2), Image.LANCZOS), t)

    boleto, t = doc_boleto()
    add("boleto-aberto.png", boleto.resize((boleto.width * 2, boleto.height * 2), Image.LANCZOS), t)
    add("boleto-aberto-foto.jpg", as_photo(boleto, tilt=2.5, scale=2.6), t, quality=78)

    nfse, t = doc_nfse()
    add("nfse-servico.png", nfse.resize((nfse.width * 2, nfse.height * 2), Image.LANCZOS), t)

    posto, t = doc_posto()
    add("posto-sat-limpo.png", posto, t)
    add("posto-sat-foto.jpg", as_photo(posto, tilt=5.0, blur=1.4, scale=2.8), t, quality=74)

    rest, t = doc_restaurante()
    add("restaurante-foto.jpg", as_photo(rest, tilt=-4.0, scale=2.8), t, quality=76)
    add("restaurante-exif.jpg", as_photo(rest, tilt=3.0, scale=2.8).rotate(-90, expand=True), t,
        exif_orientation=8)

    farm, t = doc_farmacia()
    add("farmacia-limpo.png", farm, t)
    add("farmacia-foto-escura.jpg", as_photo(farm, tilt=6.0, blur=1.8, noise=24, dark=True, scale=2.8), t,
        quality=68)

    recibo, t = doc_recibo()
    add("recibo-simples-foto.jpg", as_photo(recibo, tilt=-3.0, scale=2.4), t, quality=78)

    energia, t = doc_energia()
    add("conta-energia.png", energia.resize((energia.width * 2, energia.height * 2), Image.LANCZOS), t)

    # --- harder cases -------------------------------------------------------
    # WhatsApp shrinks photos to about 1600 px on the long edge before the bot ever sees them.
    shot = as_photo(mercado, tilt=3.0, scale=2.2)
    ratio = 1600 / max(shot.size)
    add("mercado-nfce-whatsapp.jpg", shot.resize((int(shot.width * ratio), int(shot.height * ratio)), Image.LANCZOS),
        doc_mercado()[1], quality=60)
    add("farmacia-borrada.jpg", as_photo(farm, tilt=-5.0, blur=3.2, noise=20, scale=2.8), doc_farmacia()[1], quality=60)
    add("posto-cabeca-para-baixo.jpg", as_photo(posto, tilt=4.0, scale=2.8).rotate(180), doc_posto()[1], quality=76)
    faded = Image.blend(rest, Image.new("RGB", rest.size, (252, 251, 246)), 0.62)
    add("restaurante-termico-apagado.jpg", as_photo(faded, tilt=2.0, blur=1.3, scale=2.8), doc_restaurante()[1],
        quality=72)
    small = as_photo(slip, tilt=9.0, blur=1.0, scale=1.0)
    add("maquininha-longe.jpg", small, doc_slip()[1], quality=65)
    # Nothing printed may be invented: this slip was torn above the date.
    torn, t = doc_slip()
    t = dict(t, date=None)
    w, h = torn.size
    patch = Image.new("RGB", (w, 32), (252, 251, 246))
    torn.paste(patch, (0, int(h * 0.50)))
    add("maquininha-sem-data.jpg", as_photo(torn, tilt=-3.0, scale=3.0), t, quality=76)
    # A screenshot of a card bill line is not a receipt of a purchase with a supplier CNPJ.
    crumpled = as_photo(recibo, tilt=11.0, blur=2.0, noise=26, dark=True, scale=2.0)
    add("recibo-escuro-torto.jpg", crumpled, doc_recibo()[1], quality=62)

    (OUT / "expected.json").write_text(json.dumps(expected, indent=2, ensure_ascii=False), encoding="utf-8")
    print(f"{len(expected)} samples in {OUT}")


if __name__ == "__main__":
    main()
