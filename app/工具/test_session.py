import threading,ctypes
import ctypes
def focus():
    state=(ctypes.c_uint32*(6+6*ctypes.sizeof(ctypes.c_void_p)//4))()
    state[0]=ctypes.sizeof(state)
    if not ctypes.windll.user32.GetGUIThreadInfo(0,ctypes.byref(state)):
        return None
    handles=ctypes.cast(ctypes.byref(state,8),ctypes.POINTER(ctypes.c_void_p))
    def pid(handle):
        value=ctypes.c_ulong()
        ctypes.windll.user32.GetWindowThreadProcessId(ctypes.c_void_p(handle),ctypes.byref(value))
        return value.value
    return (handles[0],handles[1],pid(handles[0]),pid(handles[1]))

from session import Input
samples=[]
end=threading.Event()
def sample():
 while not end.is_set():
  samples.append((focus(),ctypes.windll.user32.GetClipboardSequenceNumber()))
  end.wait(.015)
threading.Thread(target=sample,daemon=True).start()
try:
 with Input('--home') as home, Input('--test') as lab:
  h,_=home.frame()
  a,_=lab.frame()
  h,_=home.frame(h['token'],'read')
  assert len(h['content']['links'])==8
  a,_=lab.frame(a['token'],'click',120,55)
  assert a['title']=='clicked'
  a,_=lab.frame(a['token'],'text',160,265,'webview2 测试')
  assert 'webview2 测试' in a['title']
  h,_=home.frame(h['token'],'click',1227,500)
  h,_=home.frame(h['token'],'read')
  print(h['content']['text'][-75:])
  assert '保存' in h['content']['text']
  a,_=lab.frame(a['token'],'down')
  assert a['result']=='scrolled'
  print('two sessions OK')
finally:
 end.set()
 print('samples',len(samples),'clipboard versions',len(set(c for f,c in samples)),'focus hits',sum(bool((lab.pids|home.pids).intersection(f[2:])) for f,c in samples if f),'unknown',sum(f is None for f,c in samples))
