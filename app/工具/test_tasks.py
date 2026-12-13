"""Offline regression. Only uses embedded WebView pages, mock document responses and temp files."""
import io,json,sys,tempfile,subprocess,zipfile
from pathlib import Path
from unittest.mock import patch
from tasks import Page,batch
from attachments import fetch

def check_files(out):
    for suffix,entry in [('pdf',None),('xlsx','xl/workbook.xml'),('docx','word/document.xml')]:
        buf=io.BytesIO()
        if entry:
            with zipfile.ZipFile(buf,'w') as z:
                z.writestr('[Content_Types].xml','test')
                z.writestr(entry,'test')
        else:buf.write(b'%' + b'PDF-1.7\n%%EOF\n')
        with patch('attachments.http.client.HTTPSConnection') as conn:
            resp=conn.return_value.getresponse.return_value
            resp.status=200
            resp.getheader.return_value=str(buf.tell())
            resp.read1.side_effect=[buf.getvalue(),b'']
            result=fetch('https://example.org/','https://example.org/report.'+suffix,out)
            assert Path(result['file']).read_bytes()==buf.getvalue()
    for url in ('https://another.example.org/a.pdf','https://example.org/b.exe','http://example.org/c.xls'):
        try:fetch('https://example.org/',url,out)
        except ValueError:pass
        else:raise AssertionError(url)
    print('documents OK')

def check_session(out):
    with Page('test',out/'page') as page:
        page.frame()
        page.step('select',selector='#city',text='gz')
        page.step('fill',selector='#query',text='当前')
        page.step('wait',selector='#suggest li',contains='当前规定',timeout=3)
        page.step('clear',selector='#query')
        response=page.frame(token=page.web.token,action='wait',selector='#suggest li',timeout=.4)
        assert response['result']=='wait_timeout'
        info=page.step('read')
        assert info['tables'][0][1]==['深圳','开放'] and info['dates']==['2026年12月13日']
        assert info['links'][0]['url']=='https://example.org/info?id=71'
        page.step('submit',selector='#lookup')
        assert page.data['title']=='submitted'
    print('interaction OK')
    proc=subprocess.Popen([sys.executable,'-X','utf8',str(Path(__file__).resolve().parents[1]/'webview2.py'),'--sessions','--out',str(out/'tabs')],stdin=subprocess.PIPE,stdout=subprocess.PIPE,text=True,encoding='utf8')
    def send(**cmd):
        proc.stdin.write(json.dumps(cmd)+'\n');proc.stdin.flush()
        return json.loads(proc.stdout.readline())
    try:
        one=send(action='open',url='test',session='one')
        two=send(action='open',url='test',session='two')
        assert send(action='list')['sessions']==['one','two']
        assert 'error' in send(action='read',token=one['token'],session='two')
        assert send(action='close',session='one')['closed']=='one'
        assert send(action='read',token=two['token'],session='two')['result']=='read'
    finally:
        proc.stdin.close();proc.wait(timeout=10)
    print('sessions OK')
def check_resume(out):
    plan=out/'plan.json'
    plan.write_text(json.dumps({'jobs':[{'url':'test','wait':{'selector':'#missing','timeout':.3}},{'url':'test'}]}),'utf8')
    assert not batch(plan,out)
    result=out/'summary.json'
    first=json.loads(result.read_text('utf8'))
    assert first[0]['error']=='wait_timeout' and first[1]['ok']
    assert not batch(plan,out,True)
    second=json.loads(result.read_text('utf8'))
    assert second[1]['reused'] and first[0]['folder']!=second[0]['folder']
    print('recovery OK')
if __name__=='__main__':
    with tempfile.TemporaryDirectory() as d:
        out=Path(d)
        check_files(out);check_session(out);check_resume(out)
