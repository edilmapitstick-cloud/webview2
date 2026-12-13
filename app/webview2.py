"""Local WebView2 CLI. One JSON object per line, no desktop input."""
import argparse,sys,json
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parent/'工具'))
from tasks import Page,brief,say,serve,batch
def main():
    p=argparse.ArgumentParser(description="独立后台页面，支持交互、多会话和批量读取")
    p.add_argument("url",nargs="?",help="HTTPS 地址，或 home / test 本机测试")
    p.add_argument("--out",type=Path,required=True,help="本地输出目录")
    p.add_argument("--read",action="store_true",help="读取正文、列表、日期、表格、链接")
    p.add_argument("--ocr",action="store_true",help="识别可见区域")
    p.add_argument("--interactive",action="store_true",help="逐屏等待下一条命令")
    p.add_argument("--sessions",action="store_true",help="按会话名管理多个独立页面")
    p.add_argument("--batch",type=Path,help="批量任务 JSON")
    p.add_argument("--resume",action="store_true",help="使用批量任务原目录续跑")
    a=p.parse_args()
    if sum(map(bool,[a.url,a.sessions,a.batch]))!=1:p.error('请选择 URL、--sessions 或 --batch 其中一种')
    if a.resume and not a.batch:p.error('--resume 仅适用于批量任务')
    if not a.url and (a.read or a.ocr or a.interactive):p.error('多会话和批量模式通过 JSON 配置')
    if a.out.exists() and not a.resume:p.error('输出目录已存在，请指定新目录')
    if a.batch or a.sessions:
        a.out.mkdir(parents=True,exist_ok=a.resume)
        if a.sessions:serve(a.out)
        elif not batch(a.batch,a.out,a.resume):sys.exit(2)
        return
    with Page(a.url,a.out,a.ocr) as page:
        cmd={}
        for step in range(1,501):
            data=page.frame(**cmd)
            say(brief(data))
            if a.read and step==1:
                cmd=dict(token=data['token'],action='read')
                continue
            if not a.interactive or step==500:
                if a.read and data['result']!='read':sys.exit(2)
                break
            line=sys.stdin.readline().strip()
            if not line or line=='quit':break
            cmd=json.loads(line)
            if not isinstance(cmd,dict) or cmd.get('token')!=data['token']:raise ValueError('请核对最新画面后操作')
if __name__=='__main__':
    try:main()
    except Exception as e:
        print(json.dumps(dict(error=str(e)),ensure_ascii=False),file=sys.stderr)
        sys.exit(1)
