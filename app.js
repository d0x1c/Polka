
'use strict'
const $ = id => document.getElementById(id)
// Выбор темы хранится в браузере отдельно от складской базы.
const themeSwitch = $('themeSwitch')
function setTheme(dark) {
    document.documentElement.dataset.theme = dark ? 'dark' : 'light'
    const label = dark ? 'Светлая тема' : 'Тёмная тема'
    themeSwitch.querySelector('span').textContent = label
    themeSwitch.title = 'Включить: ' + label.toLowerCase()
    themeSwitch.setAttribute('aria-pressed', String(dark))
}
setTheme(document.documentElement.dataset.theme === 'dark')
themeSwitch.addEventListener('click', () => {
    const dark = document.documentElement.dataset.theme !== 'dark'
    setTheme(dark)
    try { localStorage.setItem('polka.theme', dark ? 'dark' : 'light') } catch {}
})

const paths = {
    shelf:'M3 4h7v7H3zM14 4h7v7h-7zM3 15h18v5H3z',
    history:'M3 5v6h6M3 11a9 9 0 1 1 2 7M12 7v5l3 2',
    shop:'M3 10l2-6h14l2 6a3 3 0 0 1-6 0 3 3 0 0 1-6 0 3 3 0 0 1-6 0M5 14v6h14v-6M10 20v-5h4v5',
    out:'M5 19 19 5M6 5h13v13', in:'M19 5 5 19M18 19H5V6',
    plus:'M5 12h14M12 5v14',minus:'M5 12h14',close:'M5 5l14 14M19 5 5 19',
    check:'M8 5H4v16h16V5h-4M8 3h8v4H8zm0 10 3 3 5-5',
    search:'M17 10a7 7 0 1 1-14 0 7 7 0 0 1 14 0m-2 5 6 6',
    download:'M12 3v12M7 10l5 5 5-5M4 16v4h16v-4',
    left:'M15 6l-6 6 6 6',right:'M9 6l6 6-6 6',
    price:'M8 21V4h6a5 5 0 0 1 0 10H5m0 4h10',
    box:'M3 7l9-5 9 5v10l-9 5-9-5zM3 7l9 5 9-5m-9 5v10M8 4l9 5',
    alert:'M12 3 2 21h20zM12 10v4m0 3v.3'
}
const icon = k => `<svg viewBox="0 0 24 24" aria-hidden="true"><path d="${paths[k]}"/></svg>`
document.querySelectorAll('[data-icon]').forEach(el=>el.insertAdjacentHTML('afterbegin',icon(el.dataset.icon)))

let data, journal=false, op, rows=[], heads=[], index=0, toastTimer
const limit=50
const esc=v=>String(v).replaceAll('&','&amp;').replaceAll('<','&lt;').replaceAll('>','&gt;')
const numberFormat=new Intl.NumberFormat('ru-RU')
const fmt=n=>numberFormat.format(Number(n))
const low=a=>Number(a[6])<=Number(a[5])

// GET получает данные, POST сохраняет операцию и возвращает новые остатки.
async function load(body) {
    const response=await fetch('/api',body?{method:'POST',headers:{'X-Stock':'1','Content-Type':'application/json'},body:JSON.stringify(body)}:{})
    const result=await response.json()
    if(result.error) throw Error(result.error)
    data=result
    const goods=data.goods
    const stats=[
        ['price','Стоимость запасов',fmt(goods.reduce((s,a)=>s+a[4]*a[6],0)/100)+' ₽'],
        ['shelf','Товарных позиций',fmt(goods.length)],
        ['box','Единиц на складе',fmt(goods.reduce((s,a)=>s+Number(a[6]),0))],
        ['alert','К пополнению',fmt(goods.filter(low).length)]
    ]
    $('stats').innerHTML=stats.map(([key,title,value])=>`<article>${icon(key)}${title}<b>${value}</b></article>`).join('')
    render()
}

function page(v) {
    journal=v
    document.querySelectorAll('nav button').forEach((b,i)=>b.classList.toggle('active',i===Number(v)))
    $('title1').textContent=v?'Журнал движений':'Остатки на складе'
    $('filter').hidden=v
    $('q').value=''
    $('filter').selectedIndex=0
    render()
}
// Сначала выбираем строки по фильтру, затем разбиваем их на страницы.
function render() {
    if(!data)return
    const query=$('q').value.trim().toLowerCase()
    const selected=$('filter').selectedIndex
    heads=journal?['Дата и время','Артикул','Товар','Изменение, шт.','Основание']:['Товар','Артикул','Категория','Цена, ₽','Остаток, шт.','Минимум','Статус']
    rows=(journal?data.history:data.goods).filter(a=>{
        if(query && !(a[1]+' '+a[2]).toLowerCase().includes(query))return false
        return journal || !selected || (selected===1?low(a):Number(a[6])===0)
    })
    draw(0)
}
function stockRow([id,sku,name,category,price,minimum,qty]) {
    const status=Number(qty)===0?'zero':Number(qty)<=Number(minimum)?'low':'ok'
    return `<tr>
        <td><div class="product"><div>${esc(name)}<small>${esc(sku)}</small></div></div></td>
        <td class="category muted">${esc(category)}</td>
        <td class="num price">${fmt(price/100)}</td>
        <td class="num stock"><strong>${fmt(qty)}</strong></td>
        <td class="num min muted">${fmt(minimum)}</td>
        <td><span class="status ${status}">${statusText[status]}</span></td>
        <td><div class="steps"><button title="Расход" aria-label="Расход" onclick="edit('out',${Number(id)})">${icon('minus')}</button><button title="Приход" aria-label="Приход" onclick="edit('in',${Number(id)})">${icon('plus')}</button></div></td>
    </tr>`
}
const statusText={zero:'Нет в наличии',low:'Мало',ok:'В наличии'}
function historyRow([date,sku,name,delta,note]) {
    const [day,time]=(date || '').split(' ')
    return `<tr><td class="date">${date ? esc(day.split('-').reverse().join('.')+' · '+time) : 'Дата не указана'}</td>
        <td><strong>${esc(name)}</strong><small>${esc(sku)}</small></td>
        <td class="num"><b style="color:${delta>0?'var(--green)':'var(--red)'}">${delta>0?'+':''}${fmt(delta)} шт.</b></td>
        <td class="note muted">${esc(note)}</td></tr>`
}
function draw(start) {
    index=Math.max(0,Math.min(start,Math.max(0,Math.ceil(rows.length/limit)-1)*limit))
    const columns=journal?['Дата и время','Товар','Изменение','Основание']:['Товар','Категория','Цена, ₽','Остаток, шт.','Минимум','Статус','']
    const end=Math.min(index+limit,rows.length)
    $('grid').innerHTML='<thead><tr>'+columns.map((name,i)=>`<th class="${i>=2 && i<=(journal?2:4)?'num':''}">${name}</th>`).join('')+
        '</tr></thead><tbody>'+rows.slice(index,end).map(journal?historyRow:stockRow).join('')+'</tbody>'
    $('total').textContent=rows.length>limit?`${index+1}–${end} из ${rows.length}`:'Показано записей: '+rows.length
    $('empty').hidden=rows.length>0
    $('paging').hidden=rows.length<=limit
    $('prev').disabled=!index
    $('next').disabled=end===rows.length
}
function edit(type,id) {
    if(!data)return
    op=type
    $('heading').textContent={new:'Новый товар',count:'Инвентаризация',out:'Расход',in:'Приход'}[op]
    $('err').textContent=''
    const controls=op==='new'?
        [['sku','Артикул'],['name','Название'],['category','Категория'],['price','Цена в целых рублях',0],['minimum','Минимальный запас, шт.',0]]:
        [['qty',op==='count'?'Фактический остаток, шт.':'Количество, шт.',op==='count'?0:1],['note','Основание операции']]
    const options=op==='new'?'':'<label>Товар<select name="product">'+data.goods.map(a=>
        `<option value="${Number(a[0])}" ${id==a[0]?'selected':''}>${esc(a[1]+''+a[2])} (${fmt(a[6])} шт.)</option>`).join('')+'</select></label>'
    $('fields').innerHTML=options+controls.map(([key,title,min])=>
        `<label>${title}<input required maxlength="100" name="${key}" ${min===undefined?'':'type="number" max="1000000" min="'+min+'"'}></label>`).join('')
    $('modal').showModal()
    $('fields').querySelector(id?'input':'input,select').focus()
}
$('f').onsubmit=async e=>{
    e.preventDefault()
    $('save').disabled=true
    try {
        await load({op,...Object.fromEntries(new FormData($('f')))})
        $('modal').close()
        $('toast').textContent=op==='new'?'Товар добавлен':'Остатки обновлены'
        $('toast').hidden=false
        clearTimeout(toastTimer)
        toastTimer=setTimeout(()=>$('toast').hidden=true,2200)
    } catch(e){$('err').textContent=e.message}
    finally{$('save').disabled=false}
}
// В CSV попадают все страницы текущей выборки.
function downloadCSV() {
    if(!data)return
    const values=journal?rows:rows.map(a=>[a[2],a[1],a[3],a[4]/100,a[6],a[5],Number(a[6])===0?'Нет в наличии':low(a)?'Мало':'В наличии'])
    const csv=[heads,...values].map(r=>r.map(v=>'"'+String(v).replace(/^[=+@-](?!\d+$)/,"'$&").replaceAll('"','""')+'"').join(';')).join('\r\n')
    const a=document.createElement('a')
    a.href=URL.createObjectURL(new Blob(['\ufeff'+csv],{type:'text/csv'}))
    a.download=journal?'history.csv':'stock.csv'
    a.click()
    setTimeout(()=>URL.revokeObjectURL(a.href),1000)
}
load().catch(()=>$('total').textContent='Запустите Stock.exe и откройте http://127.0.0.1:8788/')


