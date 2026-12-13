"""Independent input session. Review each frame before providing one action."""
import subprocess, threading, base64, re, sys
from pathlib import Path
import json
from urllib.parse import urlsplit

class Input:
    def __init__(self, url='--test'):
        if url not in ('--test','--home'):
            u=urlsplit(url)
            if u.scheme!='https' or not u.hostname or u.username is not None or u.port not in (443,None):raise ValueError('仅接受 HTTPS 网址')
        self.proc=subprocess.Popen([Path(__file__).with_name('webview')/'Session.exe',url],
            stdin=subprocess.PIPE,stdout=subprocess.PIPE,stderr=subprocess.DEVNULL,creationflags=subprocess.CREATE_NO_WINDOW)
        self.token=None
        self.pids={self.proc.pid}
    def __enter__(self):return self
    def __exit__(self,*args):self.close()
    def close(self):
        p=self.proc
        if p.poll() is None:
            try:
                p.stdin.write(b'quit\n');p.stdin.flush();p.wait(timeout=2)
            except (OSError,subprocess.TimeoutExpired):
                p.kill();p.wait()
        p.stdin.close();p.stdout.close()
    def frame(self,token=None,action='view',x=None,y=None,text=None,selector=None,contains=None,different=None,ready=False,timeout=8):
        if token!=self.token or (token is None and action!='view'):raise ValueError('请先查看最新预览')
        ops=('fill','clear','read','select','wait','submit')
        if action not in ('view','click','text','down','up')+ops:raise ValueError('未知命令')
        cmd=action
        if action in ops:
            if action not in ('read','wait') and not selector:raise ValueError('必须指定唯一 CSS 选择器')
            if action in ('fill','select') and not isinstance(text,str):raise ValueError('需要文本或选项值')
            if not isinstance(timeout,(int,float)) or not 0.1<=timeout<=30:raise ValueError('等待时间应为 0.1 至 30 秒')
            if action=='wait' and not (selector or contains or ready):raise ValueError('需要等待条件')
            args=dict(action=action,selector=selector,text=text,contains=contains,different=different,ready=ready)
            if any(not isinstance(v,str) or len(v)>8000 for k,v in args.items() if v is not None and k!='ready'):raise ValueError('参数必须是短文本')
            payload=json.dumps({k:v for k,v in args.items() if v is not None},ensure_ascii=False)
            cmd='op '+action+' '+str(int(timeout*1000))+' '+base64.b64encode(payload.encode()).decode()
        if action in ('click','text'):
            if not (type(x)==type(y)==int and 0<=x<1440 and 0<=y<1080):raise ValueError('坐标越界')
            cmd+=f' {x} {y}'
        if action=='text':
            if not isinstance(text,str) or not text.strip() or len(text.encode("utf-16-le"))>4000 or '\x00' in text:raise ValueError('无效文本')
            cmd+=' '+base64.b64encode(text.encode()).decode()
        p=self.proc
        timer=threading.Timer(65 if action=="wait" else 40,p.kill);timer.daemon=True;timer.start()
        try:
            if token:
                p.stdin.write((token+' '+cmd+'\n').encode('ascii'));p.stdin.flush()
            def line():return p.stdout.readline().strip()
            head=line().decode().split()
            if not head or head[0]!='OK':
                code=' '.join(head[1:])
                reason={'manual_review':'导航被阻止、登录失效或页面异常，请人工核对','load_timeout':'页面加载超时','page_changed':'页面已变化，请重新核对','use_preview':'此站点请使用截图预览','already_inserted':'当前会话已插入过文字','drop_refused':'目标区域不接受文字拖放'}.get(code,code or '会话已结束或等待超时，请先核对状态')
                raise RuntimeError(reason)
            self.token=head[1]
            self.pids.update(map(int,head[3:]))
            url=line().decode()
            title=base64.b64decode(line(),validate=True).decode()
            png=base64.b64decode(line(),validate=True)
            if not png.startswith(b'\x89PNG'):raise RuntimeError('未返回完整预览')
            summary=json.loads(base64.b64decode(line(),validate=True))
            result=head[2]
            if result in ops and not isinstance(summary,dict):summary={'error':'no_response'}
            if isinstance(summary,dict) and summary.get('error'):result=summary['error']
            return dict(content=summary,token=self.token,result=result,title=title,url=url),png
        except Exception:
            self.close()
            raise
        finally:timer.cancel()

