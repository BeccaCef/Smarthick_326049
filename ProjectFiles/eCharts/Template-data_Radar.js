var dom = document.getElementById('container');
var myChart = echarts.init(dom, null, {
  renderer: 'svg',
  useDirtyRect: false
});
var app = {};

var option;

option = {
  title: {
    text: 'Radar Chart'
  },
  legend: {
    data: ['BlueOne', 'GreenOne']
  },
  radar: {
    // shape: 'circle',
    indicator: [
      { name: 'Sales', max: 100 },
      { name: 'Administration', max: 100 },
      { name: 'Information Technology', max: 100 },
      { name: 'Customer Support', max: 100 },
      { name: 'Development', max: 100 },
      { name: 'Marketing', max: 100 }
    ]
  },
  series: [
    {
      name: 'Budget vs spending',
      type: 'radar',
      data: [
        {
          value: [$01, $02, $03, $04, $05, $06],
          name: 'BlueOne'
        },
        {
          value: [45, 50, 90, 66, 40, 80],
          name: 'GreenOne'
        }
      ]
    }
  ]
};

if (option && typeof option === 'object') {
  myChart.setOption(option);
}

window.addEventListener('resize', myChart.resize);