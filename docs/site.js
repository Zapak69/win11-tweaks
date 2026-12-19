document.querySelectorAll('[data-copy]').forEach(function (btn) {
  var timer;
  btn.addEventListener('click', async function () {
    var code = document.getElementById(btn.dataset.copy);
    var label = 'Copied';
    try {
      await navigator.clipboard.writeText(code.textContent);
    } catch (e) {
      getSelection().selectAllChildren(code);
      label = 'Press Ctrl+C';
    }
    btn.textContent = label;
    document.getElementById('status').textContent = label;
    clearTimeout(timer);
    timer = setTimeout(function () {
      btn.textContent = 'Copy';
      document.getElementById('status').textContent = '';
    }, 2000);
  });
});

var filters = document.querySelector('.filters');
if (filters) {
  var query = document.getElementById('q');
  var buttons = filters.querySelectorAll('[data-show]');
  var empty = document.querySelector('.empty');
  var show = 'all';

  var update = function () {
    var words = query.value.trim().toLowerCase().split(/\s+/);
    var found = 0;
    document.querySelectorAll('.group').forEach(function (group) {
      var name = group.querySelector('h2').textContent;
      var count = 0;
      group.querySelectorAll('li').forEach(function (item) {
        var text = (name + ' ' + item.textContent).toLowerCase();
        var match = (show === 'all' || item.dataset.off === show) &&
          words.every(function (w) { return text.includes(w); });
        item.hidden = !match;
        if (match) count++;
      });
      group.hidden = !count;
      var link = document.querySelector('.side a[href="#' + group.id + '"]');
      link.parentNode.hidden = !count;
      link.querySelector('span').textContent = count;
      found += count;
    });
    empty.hidden = found > 0;
    document.getElementById('status').textContent = found + ' tweaks shown';
  };

  var setShow = function (value) {
    show = value;
    buttons.forEach(function (b) { b.setAttribute('aria-pressed', b.dataset.show === value); });
    update();
  };

  query.addEventListener('input', update);
  buttons.forEach(function (b) {
    b.addEventListener('click', function () { setShow(b.dataset.show); });
  });
  document.getElementById('clear').addEventListener('click', function () {
    query.value = '';
    setShow('all');
    query.focus();
  });
  filters.hidden = false;
}
