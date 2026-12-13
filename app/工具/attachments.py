"""Explicit public document downloads. No browser cookies, redirects or automatic opening."""
from pathlib import Path
from urllib.parse import urlsplit,unquote
import hashlib,io,re,ssl,time,uuid,zipfile,http.client

LIMIT=20*1024*1024
def _check(blob,ext):
    if ext=='.pdf' and blob.startswith(b'%' + b'PDF-') and b'%%EOF' in blob[-4096:]:return
    if ext in ('.doc','.xls') and blob.startswith(bytes.fromhex('D0CF11E0A1B11AE1')):return
    if ext in ('.docx','.xlsx'):
        with zipfile.ZipFile(io.BytesIO(blob)) as z:
            names=set(z.namelist())
            main='word/document.xml' if ext=='.docx' else 'xl/workbook.xml'
            if main in names and '[Content_Types].xml' in names and not any(n.lower().endswith('vbaproject.bin') for n in names):return
    raise ValueError('附件格式与扩展名不符')
def fetch(source,url,folder):
    if not isinstance(url,str) or re.search(r'[\x00-\x20\\]',url):raise ValueError('附件链接无效')
    a,b=urlsplit(source),urlsplit(url)
    if a.scheme!='https' or b.scheme!='https' or not a.hostname or a.hostname!=b.hostname or b.port not in (None,443) or b.username is not None:
        raise ValueError('仅支持同源 HTTPS 附件')
    filename=unquote(b.path.split('/')[-1])
    ext=Path(filename).suffix.lower()
    if ext not in ('.pdf','.doc','.docx','.xls','.xlsx'):raise ValueError('不支持的附件扩展名')
    start=time.monotonic()
    conn=http.client.HTTPSConnection(b.hostname,timeout=12,context=ssl.create_default_context())
    try:
        conn.request('GET',b.path+('?' + b.query if b.query else ''),headers={'Accept-Encoding':'identity'})
        res=conn.getresponse()
        if res.status!=200:raise ValueError('附件请求未成功，HTTP '+str(res.status))
        length=int(res.getheader('Content-Length','0'))
        if length>LIMIT:raise ValueError('附件超过 20 MiB')
        data=bytearray()
        while True:
            if time.monotonic()-start>45:raise TimeoutError('下载超时')
            chunk=res.read1(65536)
            if not chunk:break
            if len(data)+len(chunk)>LIMIT:raise ValueError('附件超过 20 MiB')
            data.extend(chunk)
        if length and len(data)!=length:raise ValueError('附件不完整')
    finally:conn.close()
    _check(data,ext)
    sha=hashlib.sha256(data).hexdigest()
    name=re.sub(r'[^\w.-]','_',Path(filename).stem)[:80]
    folder=Path(folder);folder.mkdir(parents=True,exist_ok=True)
    dest=folder/(sha[:12]+'-'+name+ext)
    if dest.exists():
        if dest.stat().st_size!=len(data) or hashlib.sha256(dest.read_bytes()).hexdigest()!=sha:raise FileExistsError(dest)
    else:
        tmp=folder/(uuid.uuid4().hex+'.part')
        try:
            with tmp.open('xb') as f:f.write(data)
            if __import__('os').name=='nt':
                with open(str(tmp)+':Zone.Identifier','w') as zone:zone.write('[ZoneTransfer]\nZoneId=3\n')
            tmp.rename(dest)
        finally:tmp.unlink(missing_ok=True)
    return dict(file=str(dest),size=len(data),sha256=sha)
