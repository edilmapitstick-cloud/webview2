from pathlib import Path
import os,sys,subprocess,json,re,unicodedata

ENGINE=Path(__file__).resolve().parent/'recognition'
PYTHON=Path(sys.executable)
def detect(png):
    p=subprocess.run([PYTHON,'-I','-X','utf8',ENGINE/'read.py'],input=png,capture_output=True,
        creationflags=subprocess.CREATE_NO_WINDOW,timeout=35)
    if p.returncode:raise ValueError('本机正文识别未启动，请检查识别模块')
    lines=json.loads(p.stdout)
    if not lines or any(re.search('请完成验证|请先登录|安全验证|访问异常|滑动验证|请完成安全|访问频繁|安全校验|扫码登录',t) for x,y,t,v in lines):
        raise ValueError('页面异常，请核对登录或验证状态')
    return lines

