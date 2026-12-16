var dom = document.getElementById('container');
var myChart = echarts.init(dom, null, {
    renderer: 'svg',
    useDirtyRect: false
});
var app = {};

var option;

option = {
    color: ['#ff7f50', '#87cefa', '#da70d6', '#32cd32', '#6495ed', '#ff69b4', '#ba55d3', '#cd5c5c'],
    backgroundColor: 'transparent',
    legend: {
        formatter: function (name) {
            // Supponiamo che tu abbia una mappa dei valori per ogni serie
            let values = {
                'rose 1': $01,
                'rose 2': $02,
                'rose 3': $03,
                'rose 4': $04,
                'rose 5': $05,
                'rose 6': $06
            };
            return name + ' (' + (values[name] || 0) + ')';
        },
        top: 'top'
    },
    /*toolbox: {
        show: true,
        feature: {
            mark: { show: true },
            dataView: { show: true, readOnly: false },
            restore: { show: true },
            saveAsImage: { show: true }
        }
    },*/
    series: [
        {
            name: 'Nightingale Chart',
            type: 'pie',
            radius: ['20%', '80%'],
            center: ['50%', '50%'],
            roseType: 'area',
            itemStyle: {
                borderRadius: 8
            },
            label: {
                show: true, // Mostra le etichette
                formatter: '{c}', // Formato dell'etichetta (nome, valore, percentuale)
                color: 'black' // Colore del testo
            },
            labelLine: {
                show: true, // Mostra le linee guida
                lineStyle: {
                    color: '#000' // Colore delle linee guida
                },
                smooth: 0.2, // Linea smussata
                length: 10, // Lunghezza della linea
                length2: 15 // Lunghezza della linea dopo l'angolo
            },
            data: [
                { value: $01, name: 'rose 1' },
                { value: $02, name: 'rose 2' },
                { value: $03, name: 'rose 3' },
                { value: $04, name: 'rose 4' },
                { value: $05, name: 'rose 5' },
                { value: $06, name: 'rose 6' }
            ]
        }
    ]

};

if (option && typeof option === 'object') {
    myChart.setOption(option);
}

window.addEventListener('resize', myChart.resize);