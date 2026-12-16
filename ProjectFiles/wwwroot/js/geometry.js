        // Impostazioni di base
        const scene = new THREE.Scene();
        const camera = new THREE.PerspectiveCamera(80, window.innerWidth / window.innerHeight, 0.1, 10000);
        const renderer = new THREE.WebGLRenderer();
        renderer.setSize(window.innerWidth, window.innerHeight);
        document.body.appendChild(renderer.domElement);

        // Controlli per rotazione e zoom
        const controls = new THREE.OrbitControls(camera, renderer.domElement);

        const light = new THREE.AmbientLight( 0x101010 ); // soft white light
        //scene.add( light );
        
        const directionalLight = new THREE.DirectionalLight(0xffffff, 1);
        directionalLight.position.set(4000, 4000, 4000);
        scene.add(directionalLight);
        const directionalLight2 = new THREE.DirectionalLight(0xffffff, 1);
        directionalLight2.position.set(-4000, 4000, -4000);
        scene.add(directionalLight2);

        // Caricamento dell'oggetto .obj
        const loader = new THREE.OBJLoader();
        loader.load(
            './models/Geometry.obj',
            function (object) {
                scene.add(object);
                object.position.set(-2000,0,-1500);
            },
            function (xhr) {
                console.log((xhr.loaded / xhr.total * 100) + '% caricato');
            },
            function (error) {
                console.error('Errore nel caricamento dell\'oggetto', error);
            }
        );

        // Posizionamento della camera
        camera.position.x = 2500;
        camera.position.y = 5000;
        camera.position.z = 5000;

        // Funzione di animazione
        function animate() {
            requestAnimationFrame(animate);
            controls.update();
            renderer.render(scene, camera);
        }
        animate();

        // Adattamento della scena al ridimensionamento della finestra
        window.addEventListener('resize', () => {
            camera.aspect = window.innerWidth / window.innerHeight;
            camera.updateProjectionMatrix();
            renderer.setSize(window.innerWidth, window.innerHeight);
        });
