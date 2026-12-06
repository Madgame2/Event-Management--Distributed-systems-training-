pipeline {
    agent any

    environment {
        NUGET_PACKAGES = '/var/jenkins_home/.nuget/packages'
        NUGET_HTTP_TIMEOUT = '300'
        KUBECONFIG = '/var/jenkins_home/.kube/config'
    }

    stages {
        stage('Checkout') {
            steps {
                checkout scm
                sh 'git log -1 --oneline'
            }
        }
        
        stage('Restore') {
            steps {
                retry(3) {
                    sh 'dotnet restore Server/Server.csproj'
                    sh 'dotnet restore Tests/Tests.csproj'
                }
            }
        }
            
        stage('Build') {
            steps {
                sh 'dotnet build Server/Server.csproj --configuration Release --no-restore'
            }
        }
       
       stage('Test') {
           steps {
               sh 'dotnet test Tests/Tests.csproj --configuration Release --no-restore --logger "trx" --results-directory TestResults'
           }
           post {
               always {
                   archiveArtifacts artifacts: 'TestResults/*.trx', allowEmptyArchive: true
               }
           }
       }
       
        stage('Package') {
            steps {
                retry(3) {
                    sh 'docker build -t riot-server:${BUILD_NUMBER} -f Server/Dockerfile Server'
                }
            }
        }

        stage('Deploy') {
            steps {
                sh 'kubectl set image deployment/riot-server server=riot-server:${BUILD_NUMBER}'
                sh 'kubectl rollout status deployment/riot-server --timeout=180s'
                sh 'kubectl get deployments'
                sh 'kubectl get pods'
            }
        }
    }
}